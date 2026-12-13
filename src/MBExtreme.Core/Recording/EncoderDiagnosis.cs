using System.Text.RegularExpressions;

namespace MBExtreme.Core.Recording;

/// <summary>Por que um codificador não passou no teste.</summary>
public enum EncoderProblem { None, OldDriver, NoHardware, Busy, NoAnswer, Other }

/// <summary>Resultado do teste de um codificador: funcionou ou o motivo (já em português, com o que fazer).</summary>
public sealed record EncoderTestResult(EncoderOption Option, EncoderProblem Problem, string Detail)
{
    public bool Works => Problem == EncoderProblem.None;

    public string Text => EncoderDiagnosis.Text(Option, Problem);
}

/// <summary>
/// Traduz a mensagem do FFmpeg quando o codificador da placa falha. O codificador fica no driver da placa (NVIDIA, AMD, Intel):
/// a causa mais comum é driver antigo para a versão do motor de vídeo, ou a placa sem aquele formato (AV1 só nas mais novas).
/// </summary>
public static class EncoderDiagnosis
{
    private static readonly Regex OldDriver = new(
        @"driver does not support the required nvenc api version|minimum required nvidia driver|nvenc api version|update.*driver|driver.*(too old|outdated)|amf.*(runtime|version).*(old|unsupported|mismatch)|mfx.*version",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex NoHardware = new(
        @"no (nvenc )?capable devices|no device available|cannot load (nvcuda|nvencodeapi|amfrt64)|dll amfrt64\.dll failed|amf failed to initiali[sz]e|unsupported device|device type .* not (supported|available)|error creating a mfx session|no (usable|suitable) (encoder|device)|could not (find|create) .*(device|encoder)|encoder not found|no hardware mft|hardware mft",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Busy = new(
        @"out of memory|incompatible client key|too many (concurrent )?sessions|resource busy|device (is )?busy",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static EncoderProblem Classify(int? exitCode, string errorOutput, bool timedOut)
    {
        if (timedOut) return EncoderProblem.NoAnswer;
        if (exitCode == 0) return EncoderProblem.None;
        if (OldDriver.IsMatch(errorOutput)) return EncoderProblem.OldDriver;
        if (Busy.IsMatch(errorOutput)) return EncoderProblem.Busy;
        if (NoHardware.IsMatch(errorOutput)) return EncoderProblem.NoHardware;
        return EncoderProblem.Other;
    }

    /// <summary>Frase curta para a tela: o que houve e o que fazer.</summary>
    public static string Text(EncoderOption option, EncoderProblem problem)
    {
        string maker = option.Kind switch { EncoderKind.Nvenc => "NVIDIA", EncoderKind.Amf => "AMD", EncoderKind.Qsv => "Intel", _ => "" };
        return problem switch
        {
            EncoderProblem.None => $"{option.Title}: funciona.",
            EncoderProblem.OldDriver => $"{option.Title}: o driver de vídeo{(maker.Length > 0 ? " da " + maker : "")} está antigo para este codificador. Atualize em Drivers e BIOS e teste de novo.",
            EncoderProblem.NoHardware when option.Codec == VideoCodec.Av1 => $"{option.Title}: esta placa não grava em AV1 (só as mais novas). Os outros formatos continuam valendo.",
            EncoderProblem.NoHardware => $"{option.Title}: esta placa não tem este codificador.",
            EncoderProblem.Busy => $"{option.Title}: ocupado por outro programa (OBS, Discord, app da placa). Feche-o e teste de novo.",
            EncoderProblem.NoAnswer => $"{option.Title}: o driver não respondeu no teste. Reinicie o PC ou atualize o driver.",
            _ => $"{option.Title}: não funcionou neste PC.",
        };
    }

    /// <summary>Última linha útil da saída do FFmpeg (para o detalhe técnico), sem passar de 200 letras.</summary>
    public static string LastLine(string errorOutput)
    {
        var line = errorOutput.Replace("\r", "").Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
        return line.Length > 200 ? line[..200] : line;
    }

    /// <summary>Resumo para o topo da tela depois do teste.</summary>
    public static string Summary(IReadOnlyList<EncoderTestResult> results)
    {
        int gpu = results.Count(r => r.Works && r.Option.Kind is not (EncoderKind.Software or EncoderKind.MediaFoundation));
        bool windows = results.Any(r => r.Works && r.Option.Kind == EncoderKind.MediaFoundation);
        bool oldDriver = results.Any(r => r.Problem == EncoderProblem.OldDriver);
        if (gpu > 0) return $"{gpu} codificador(es) da placa de vídeo prontos.";
        if (windows) return "O codificador da placa recusou o teste; vamos usar o do Windows, que também usa a placa." + (oldDriver ? " Atualize o driver de vídeo para voltar ao da placa." : "");
        return oldDriver
            ? "O driver de vídeo está antigo para os codificadores da placa. Atualize em Drivers e BIOS e clique em \"Testar de novo\". Por enquanto, o processador codifica (pesa no jogo)."
            : "Nenhum codificador da placa de vídeo funcionou. Por enquanto, o processador codifica (pesa no jogo).";
    }
}
