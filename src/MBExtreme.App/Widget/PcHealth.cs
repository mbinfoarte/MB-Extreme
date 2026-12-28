using MBExtreme.Core.Diagnostics;

namespace MBExtreme.UI.Widget;

/// <summary>Nota de saúde da última análise, a mesma do Painel (os itens ignorados não contam). Sem análise, não inventa nota.</summary>
internal static class PcHealth
{
    public static (int? Score, DateTimeOffset? When) Last()
    {
        var s = AppServices.Settings;
        var last = new DiagnosticHistory().Load().OrderByDescending(x => x.Started).FirstOrDefault();
        if (s.LastHealthUtc is { } utc && s.LastHealthScore is { } score)
        {
            var when = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
            if (last is null || last.Started <= when) return (score, when.ToLocalTime());
        }
        return last is null ? (null, null) : (HealthScore.Of(last), last.Started.ToLocalTime());
    }
}
