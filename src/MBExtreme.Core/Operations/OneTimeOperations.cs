using MBExtreme.Core.Windows;

namespace MBExtreme.Core.Operations;

/// <summary>Ação única: acerta o relógio pela internet (serviço de hora do Windows). Não tem o que desfazer.</summary>
public sealed class ClockSyncOperation : IOperation
{
    public OperationInfo Info { get; } = new("once-clock-sync", OperationKind.Other, "Acertar o relógio pela internet",
        NeedsAdmin: true, Reversible: false, Typical: TimeSpan.FromSeconds(15));

    public OperationResult Execute(IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Ligando o serviço de hora do Windows...");
        Shell.Run("sc.exe", "config", "w32time", "start=", "demand");
        Shell.Run("net.exe", "start", "w32time");
        ct.ThrowIfCancellationRequested();
        progress?.Report("Acertando o relógio...");
        var (code, output, _) = Shell.Run("w32tm.exe", "/resync", "/force");
        return code == 0 ? OperationResult.Ok("Relógio acertado.") : OperationResult.Fail("O Windows não conseguiu acertar o relógio agora. " + output.Trim());
    }
}
