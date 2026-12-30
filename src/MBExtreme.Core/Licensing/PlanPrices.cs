using System.Globalization;

namespace MBExtreme.Core.Licensing;

/// <summary>
/// Preço mensal de cada plano, para os textos do programa (quem cobra é o site, com a mesma tabela em functions/src/prices.ts).
/// A tabela de 2027 entra sozinha quando a promoção de Natal acaba.
/// </summary>
public static class PlanPrices
{
    public static readonly DateTimeOffset NewPricesAt = new(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(-3));
    private static readonly CultureInfo Br = new("pt-BR");

    public static decimal Monthly(string plan, DateTimeOffset now)
    {
        bool current = now >= NewPricesAt;
        return plan switch
        {
            FeaturePolicy.Essencial => current ? 14.90m : 24.90m,
            FeaturePolicy.Gamer => current ? 24.90m : 39.90m,
            FeaturePolicy.Creator => current ? 39.90m : 69.90m,
            FeaturePolicy.Tecnico => current ? 79.90m : 99.90m,
            _ => 0m,
        };
    }

    /// <summary>"R$ 14,90/mês".</summary>
    public static string MonthlyText(string plan, DateTimeOffset now) => $"R$ {Monthly(plan, now).ToString("0.00", Br)}/mês";
}
