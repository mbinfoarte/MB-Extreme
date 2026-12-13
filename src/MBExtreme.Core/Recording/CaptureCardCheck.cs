using System.Globalization;
using System.Text.RegularExpressions;

namespace MBExtreme.Core.Recording;

/// <summary>Resultado do "Testar a placa": quantos quadros chegaram de verdade e, se deu errado, o motivo em palavras simples.</summary>
public sealed record CaptureCardResult(bool Ok, bool Busy, bool NotFound, double MeasuredFps, string Message);

/// <summary>
/// Teste curto da placa de captura: abre a placa pelo FFmpeg por alguns segundos, conta os quadros e lê os erros.
/// Só lê; não muda nada no Windows nem na placa.
/// </summary>
public static class CaptureCardCheck
{
    public const int Seconds = 3;

    private static readonly Regex FrameCount = new(@"frame=\s*(\d+)", RegexOptions.Compiled);
    private static readonly Regex BusyWords = new(
        @"already in use|Could not run graph|device or resource busy|0x800700aa|0x80070020|being used by another",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MissingWords = new(
        @"Could not find video device|Could not enumerate video devices|No such device",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Argumentos do teste: lê a placa no modo escolhido por poucos segundos e descarta a imagem.</summary>
    public static string[] ProbeArgs(string device)
    {
        var args = new List<string> { "-hide_banner", "-nostdin" };
        args.AddRange(CameraSource.CardInputArgs(device));
        args.AddRange(new[] { "-t", Seconds.ToString(CultureInfo.InvariantCulture), "-an", "-f", "null", "-" });
        return args.ToArray();
    }

    /// <summary>Lê a saída do FFmpeg. <paramref name="expectedFps"/> é o do modo escolhido (0 = não sei).</summary>
    public static CaptureCardResult Analyze(string ffmpegText, double expectedFps, double seconds = Seconds)
    {
        ffmpegText ??= "";
        if (MissingWords.IsMatch(ffmpegText))
            return new(false, false, true, 0, "Não achei a placa. Confira o cabo e se ela aparece no Windows, depois procure de novo.");
        if (BusyWords.IsMatch(ffmpegText))
            return new(false, true, false, 0, "A placa está sendo usada por outro programa (OBS, o app do fabricante ou outro). Feche esse programa e teste de novo.");

        var matches = FrameCount.Matches(ffmpegText);
        int frames = matches.Count > 0 ? int.Parse(matches[^1].Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        if (frames == 0)
            return new(false, false, false, 0, "A placa abriu, mas não chegou imagem. Ligue o console ou o PC do jogo e confira o cabo HDMI.");

        double fps = seconds > 0 ? Math.Round(frames / seconds, 1) : 0;
        if (expectedFps > 0 && fps < expectedFps * 0.8)
            return new(false, false, false, fps,
                $"Chegaram só {fps:0} quadros por segundo (o modo pede {expectedFps:0}). Se a placa estiver numa porta USB 2.0, troque para uma USB 3 (geralmente azul) ou escolha um modo menor.");
        return new(true, false, false, fps, $"Tudo certo: {fps:0} quadros por segundo chegando.");
    }

    /// <summary>Texto do cartão da placa: "Elgato HD60 X · 1920×1080 · 60 fps · som ok".</summary>
    public static string Summary(string card, CameraMode? mode, bool hasSound) =>
        card + (mode is null ? "" : $" · {mode.Width}×{mode.Height} · {mode.CardFps} fps") + (hasSound ? " · som ok" : " · sem som");
}
