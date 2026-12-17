namespace MBExtreme.Core.Notices;

/// <summary>
/// Uma etapa de campanha: desconto, início e fim. <paramref name="Natal"/> liga o visual de Natal e vale no mensal e no anual;
/// <paramref name="BulkPercent"/> é o desconto com <paramref name="BulkSeats"/> computadores ou mais; <paramref name="ReferralMonths"/> são os meses
/// que quem tem o anual ganha indicando um amigo.
/// </summary>
public sealed record PromoStep(int Percent, DateTimeOffset Start, DateTimeOffset End, string Label, bool Natal = false, int BulkPercent = 0, int BulkSeats = 0, int ReferralMonths = 0)
{
    /// <summary>"50% OFF no plano anual · 1º ano" (Black Friday) ou "50% OFF no 1º mês ou no 1º ano" (Natal).</summary>
    public string Offer => Natal ? $"{Percent}% OFF no 1º mês ou no 1º ano" : $"{Percent}% OFF no plano anual · 1º ano";

    /// <summary>Texto da faixa da janela.</summary>
    public string StripText => Natal && ReferralMonths > 0 ? $"{Offer} · indique e ganhe +{ReferralMonths} meses" : Offer;

    /// <summary>Texto do aviso no sino.</summary>
    public string NoticeText => Natal
        ? $"{Percent}% de desconto na 1ª cobrança: 1º mês no mensal ou 1º ano no anual." +
          (BulkSeats > 0 ? $" Com {BulkSeats} computadores ou mais: {BulkPercent}% OFF." : "") +
          (ReferralMonths > 0 ? $" Indique um amigo: se ele assinar, você ganha +{ReferralMonths} meses no plano anual." : "") +
          $" Até {End.AddMinutes(-1).ToOffset(TimeSpan.FromHours(-3)):dd/MM}."
        : $"{Percent}% de desconto no plano anual do MB Extreme (1º ano). Clique em Aproveitar na faixa da janela ou veja os planos no site.";
}

/// <summary>
/// Campanhas do MB Extreme, nas mesmas datas do site e do servidor (horário de Brasília). O desconto é aplicado no pagamento do site;
/// aqui o programa só avisa.
/// <list type="bullet">
/// <item>Black Friday 2026: 40% no plano anual de 24/11 a 01/12 e 50% nas 48 horas de 27 e 28/11. Só o 1º ano.</item>
/// <item>Natal 2026: de 17/12 às 20h até 31/12 às 23h59. 50% no 1º mês (mensal) ou no 1º ano (anual), 60% com 5 PCs ou mais, e +3 meses
/// para quem tem o anual e indica um amigo que assina.</item>
/// </list>
/// </summary>
public static class BlackFriday
{
    private static readonly TimeSpan Brt = TimeSpan.FromHours(-3);

    public static IReadOnlyList<PromoStep> Steps { get; } = new PromoStep[]
    {
        new(50, new DateTimeOffset(2026, 11, 27, 0, 0, 0, Brt), new DateTimeOffset(2026, 11, 29, 0, 0, 0, Brt), "48 horas de Black Friday"),
        new(40, new DateTimeOffset(2026, 11, 24, 0, 0, 0, Brt), new DateTimeOffset(2026, 12, 2, 0, 0, 0, Brt), "Black Friday MB Extreme"),
        new(50, new DateTimeOffset(2026, 12, 17, 20, 0, 0, Brt), new DateTimeOffset(2027, 1, 1, 0, 0, 0, Brt), "Natal MB Extreme", Natal: true, BulkPercent: 60, BulkSeats: 5, ReferralMonths: 3),
    };

    /// <summary>Etapa que vale agora (a de 50% tem prioridade), ou null.</summary>
    public static PromoStep? Active(DateTimeOffset now) => Steps.FirstOrDefault(s => now >= s.Start && now < s.End);

    /// <summary>
    /// Quem vê a faixa: grátis, teste e plano mensal. Quem já paga o anual (período pago de mais de 40 dias pela frente) ou tem chave
    /// sem vencimento (cortesia) não vê.
    /// </summary>
    public static bool ShouldShow(bool paid, DateTimeOffset? periodEnd, bool noEndDate, DateTimeOffset now) => ShouldShow(null, paid, periodEnd, noEndDate, now);

    /// <summary>
    /// No Natal a faixa aparece para todos com conta: quem já paga o anual também se interessa pela indicação (+3 meses) e pelo pacote
    /// de computadores. Nas outras campanhas, vale a regra de <see cref="ShouldShow(bool, DateTimeOffset?, bool, DateTimeOffset)"/>.
    /// </summary>
    public static bool ShouldShow(PromoStep? step, bool paid, DateTimeOffset? periodEnd, bool noEndDate, DateTimeOffset now)
    {
        if (step?.Natal == true) return !noEndDate || !paid;
        if (!paid) return true;
        if (noEndDate) return false;
        return periodEnd is not { } end || end - now <= TimeSpan.FromDays(40);
    }

    /// <summary>"2d 03:12:45" até o fim da etapa.</summary>
    public static string Countdown(PromoStep step, DateTimeOffset now)
    {
        var left = step.End - now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        return (left.Days > 0 ? left.Days + "d " : "") + left.ToString(@"hh\:mm\:ss");
    }

    /// <summary>Id do aviso no sino (um por etapa).</summary>
    public static string NoticeId(PromoStep step) => step.Natal ? "natal-2026" : "black-friday-2026-" + step.Percent;

    public const string SitePath = "/?origem=programa#planos";
}
