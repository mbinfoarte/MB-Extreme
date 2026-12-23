namespace MBExtreme.Core.Licensing;

/// <summary>
/// Quando mostrar o aviso "Gostou do MB Extreme? Crie sua conta grátis" para quem pulou o cadastro: depois de 10 minutos de uso e no
/// máximo 1 vez por dia.
/// </summary>
public static class AccountReminder
{
    public static readonly TimeSpan After = TimeSpan.FromMinutes(10);

    public static string Day(DateTime now) => now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static bool ShouldShow(bool visitor, DateTime startedAt, DateTime now, string? lastDay) =>
        visitor && now - startedAt >= After && lastDay != Day(now);
}
