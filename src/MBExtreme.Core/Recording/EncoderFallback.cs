using System.Text.RegularExpressions;

namespace MBExtreme.Core.Recording;

/// <summary>
/// Quando o codificador da placa trava no meio da live (driver, memória da placa, outro programa pegou a placa), o estúdio volta sozinho
/// com o próximo codificador que passou no teste, sem esperar a pessoa. Aqui ficam as regras: se foi o codificador e qual é o próximo.
/// </summary>
public static class EncoderFallback
{
    private static readonly Regex EncoderWords = new(
        @"nvenc|amf|qsv|mfx|_mf\b|media ?foundation|cuda|d3d11|encoder|encoding|encode",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex FailureWords = new(
        @"error|fail|cannot|could not|unable|lost|reset|out of memory|timed? ?out",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>As últimas mensagens do FFmpeg mostram o codificador falhando (e não a internet, a captura ou o disco)?</summary>
    public static bool LooksLikeEncoderCrash(IEnumerable<string> lastLines, EncoderOption current)
    {
        ArgumentNullException.ThrowIfNull(lastLines);
        ArgumentNullException.ThrowIfNull(current);
        foreach (string line in lastLines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            bool mentionsEncoder = line.Contains(current.FfmpegName, StringComparison.OrdinalIgnoreCase) || EncoderWords.IsMatch(line);
            if (mentionsEncoder && FailureWords.IsMatch(line)) return true;
        }
        return false;
    }

    /// <summary>
    /// O próximo codificador para tentar: o de maior nota que ainda não falhou. Fica no mesmo formato (H.264, H.265, AV1) ou volta para o
    /// H.264, que todas as plataformas aceitam. O processador só entra quando não sobra nenhum da placa nem do Windows.
    /// </summary>
    public static EncoderOption? Next(EncoderOption current, IReadOnlyList<EncoderOption> available, IReadOnlyCollection<string> alreadyFailed)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(alreadyFailed);
        return available
            .Where(e => !string.Equals(e.FfmpegName, current.FfmpegName, StringComparison.OrdinalIgnoreCase))
            .Where(e => !alreadyFailed.Contains(e.FfmpegName, StringComparer.OrdinalIgnoreCase))
            .Where(e => e.Codec == current.Codec || e.Codec == VideoCodec.H264)
            .OrderBy(e => e.Kind == EncoderKind.Software ? 1 : 0)
            .ThenBy(e => e.Codec == current.Codec ? 0 : 1)
            .ThenByDescending(EncoderChoice.Score)
            .FirstOrDefault();
    }

    /// <summary>Aviso curto para a tela depois da troca.</summary>
    public static string Notice(EncoderOption failed, EncoderOption next) =>
        $"O codificador {failed.Title} travou. Troquei para {next.Title} e a live voltou em alguns segundos." +
        (next.Kind == EncoderKind.Software ? " O processador pesa no jogo: atualize o driver de vídeo e teste de novo." : "");
}
