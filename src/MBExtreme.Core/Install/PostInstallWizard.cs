using System.Globalization;
using MBExtreme.Core.Operations;
using MBExtreme.Core.Windows;

namespace MBExtreme.Core.Install;

/// <summary>As 7 etapas da Pós-formatação, na ordem em que o programa trabalha.</summary>
public enum PostInstallStep { Protection, WindowsUpdate, Activation, Clean, Programs, Settings, Review }

public enum ActivationState { Unknown, Activated, NotActivated }

/// <summary>Regras da Pós-formatação que não dependem da tela: títulos, tempo estimado e leitura do Windows Update e da ativação.</summary>
public static class PostInstallWizard
{
    public static IReadOnlyList<(PostInstallStep Step, string Title)> Steps { get; } = new[]
    {
        (PostInstallStep.Protection, "Proteção"),
        (PostInstallStep.WindowsUpdate, "Windows Update"),
        (PostInstallStep.Activation, "Ativação"),
        (PostInstallStep.Clean, "Limpar o Windows"),
        (PostInstallStep.Programs, "Programas"),
        (PostInstallStep.Settings, "Configurações"),
        (PostInstallStep.Review, "Revisar e executar"),
    };

    /// <summary>Minutos estimados (sem o Windows Update, que varia): ponto de restauração ~2 min, app removido ~20 s, ajuste ~6 s, programa pelo tempo de cada um.</summary>
    public static double EstimateMinutes(bool restorePoint, int apps, int settings, IEnumerable<double> programMinutes) =>
        (restorePoint ? 2 : 0) + apps * 0.33 + settings * 0.1 + programMinutes.Sum();

    /// <summary>Tempo típico de instalação de um programa pelo tamanho do instalador (bibliotecas pequenas ~1 min, pacotes grandes ~5 min).</summary>
    public static double ProgramMinutes(string id) => id switch
    {
        _ when id.StartsWith("Microsoft.VCRedist", StringComparison.OrdinalIgnoreCase) || id.StartsWith("Microsoft.DotNet", StringComparison.OrdinalIgnoreCase) => 1,
        _ when id.Contains("Office", StringComparison.OrdinalIgnoreCase) || id.Contains("Blender", StringComparison.OrdinalIgnoreCase)
            || id.Contains("VisualStudio", StringComparison.OrdinalIgnoreCase) || id.Contains("Adobe", StringComparison.OrdinalIgnoreCase) => 4,
        _ => 2,
    };

    /// <summary>"2 etapas · 4 programas · 5 config. · ~7 min + Windows Update".</summary>
    public static string Summary(bool restorePoint, bool windowsUpdate, int apps, int programs, int settings, double minutes)
    {
        var parts = new List<string>();
        int steps = (restorePoint ? 1 : 0) + (windowsUpdate ? 1 : 0);
        if (steps > 0) parts.Add(steps == 1 ? "1 etapa" : $"{steps} etapas");
        if (apps > 0) parts.Add(apps == 1 ? "1 app para remover" : $"{apps} apps para remover");
        if (programs > 0) parts.Add(programs == 1 ? "1 programa" : $"{programs} programas");
        if (settings > 0) parts.Add($"{settings} config.");
        if (parts.Count == 0) return "Nada marcado";
        string time = minutes < 1 ? "menos de 1 min" : $"~{Math.Ceiling(minutes).ToString(CultureInfo.InvariantCulture)} min";
        return string.Join(" · ", parts) + " · " + time + (windowsUpdate ? " + Windows Update" : "");
    }

    /// <summary>Tempo de um item da revisão, em palavras.</summary>
    public static string TimeText(double minutes) => minutes switch
    {
        < 0 => "varia",
        < 0.5 => "segundos",
        < 1 => "< 1 min",
        _ => $"~{Math.Ceiling(minutes).ToString(CultureInfo.InvariantCulture)} min",
    };

    // ---------------------------------------------------------------- ativação

    /// <summary>
    /// Situação da licença do Windows pelo CIM (SoftwareLicensingProduct do Windows, LicenseStatus 1 = ativado).
    /// Só lê: o programa nunca ativa o Windows sozinho.
    /// </summary>
    public static ActivationState ReadActivation()
    {
        if (!OperatingSystem.IsWindows()) return ActivationState.Unknown;
        var (code, output, _) = Shell.Run("powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
            "(Get-CimInstance SoftwareLicensingProduct -Filter \"ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL\" | Select-Object -ExpandProperty LicenseStatus) -join ','");
        return code == 0 ? ParseActivation(output) : ActivationState.Unknown;
    }

    /// <summary>"1" (ou qualquer licença com 1) = ativado; números sem 1 = não ativado; vazio = não sabe.</summary>
    public static ActivationState ParseActivation(string output)
    {
        var numbers = output.Split(new[] { ',', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : -1).Where(n => n >= 0).ToList();
        if (numbers.Count == 0) return ActivationState.Unknown;
        return numbers.Contains(1) ? ActivationState.Activated : ActivationState.NotActivated;
    }

    // ---------------------------------------------------------------- Windows Update (pela API do próprio Windows)

    private const string Criteria = "IsInstalled=0 and IsHidden=0";

    /// <summary>Procura atualizações pendentes. Devolve os títulos (null = não deu para procurar).</summary>
    public static IReadOnlyList<string>? SearchUpdates()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var (code, output, _) = Shell.RunUtf8("powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
            "[Console]::OutputEncoding=[Text.Encoding]::UTF8; $s=New-Object -ComObject Microsoft.Update.Session; " +
            $"$r=$s.CreateUpdateSearcher().Search(\"{Criteria}\"); 'MBX-OK'; foreach($u in $r.Updates){{ $u.Title }}");
        return code == 0 ? ParseUpdateTitles(output) : null;
    }

    public static IReadOnlyList<string>? ParseUpdateTitles(string output)
    {
        var lines = output.Replace("\r", "").Split('\n').Select(l => l.Trim()).ToList();
        int ok = lines.IndexOf("MBX-OK");
        return ok < 0 ? null : lines.Skip(ok + 1).Where(l => l.Length > 0).ToList();
    }

    /// <summary>Baixa e instala tudo o que a busca achar. Saída: "quantidade|pede reinício (0/1)|código (2 = ok, 3 = ok com erros)".</summary>
    public static string InstallScript =>
        "$s=New-Object -ComObject Microsoft.Update.Session; " +
        $"$u=$s.CreateUpdateSearcher().Search(\"{Criteria}\").Updates; " +
        "if($u.Count -eq 0){ 'MBX|0|0|2'; exit }; " +
        "$c=New-Object -ComObject Microsoft.Update.UpdateColl; foreach($x in $u){ if(-not $x.EulaAccepted){ $x.AcceptEula() }; [void]$c.Add($x) }; " +
        "$d=$s.CreateUpdateDownloader(); $d.Updates=$c; [void]$d.Download(); " +
        "$i=$s.CreateUpdateInstaller(); $i.Updates=$c; $res=$i.Install(); " +
        "'MBX|' + $c.Count + '|' + [int]$res.RebootRequired + '|' + [int]$res.ResultCode";

    public sealed record UpdateInstallResult(int Count, bool RebootRequired, int ResultCode)
    {
        public bool Ok => ResultCode is 2 or 3;
    }

    public static UpdateInstallResult? ParseInstall(string output)
    {
        var line = output.Replace("\r", "").Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("MBX|", StringComparison.Ordinal));
        if (line is null) return null;
        var p = line.Split('|');
        if (p.Length < 4 || !int.TryParse(p[1], out int count) || !int.TryParse(p[2], out int reboot) || !int.TryParse(p[3], out int code)) return null;
        return new UpdateInstallResult(count, reboot != 0, code);
    }
}

/// <summary>Etapa "Windows Update" da fila: baixa e instala as atualizações pela API do Windows. Não tem volta (o Windows cuida das atualizações).</summary>
public sealed class WindowsUpdateOperation : IOperation
{
    public OperationInfo Info { get; } = new("postinstall-windows-update", OperationKind.Other, "Windows Update (atualizações e drivers do Windows)",
        NeedsAdmin: true, Reversible: false, Typical: TimeSpan.FromMinutes(20));

    public OperationResult Execute(IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Procurando, baixando e instalando as atualizações. Pode demorar...");
        var (code, output, error) = Shell.Run("powershell.exe", "-NoProfile", "-NonInteractive", "-Command", PostInstallWizard.InstallScript);
        var result = PostInstallWizard.ParseInstall(output);
        if (code != 0 || result is null) return OperationResult.Fail("O Windows Update não respondeu. Tente pelo botão \"Abrir o Windows Update\". " + error.Trim());
        if (result.Count == 0) return OperationResult.Skip("Nenhuma atualização pendente.");
        if (!result.Ok) return OperationResult.Fail($"{result.Count} atualização(ões): o Windows informou falha (código {result.ResultCode}).");
        return result.RebootRequired
            ? OperationResult.Reboot($"{result.Count} atualização(ões) instaladas. Reinicie o PC para terminar; depois, abra a Pós-formatação para continuar.")
            : OperationResult.Ok($"{result.Count} atualização(ões) instaladas.");
    }
}
