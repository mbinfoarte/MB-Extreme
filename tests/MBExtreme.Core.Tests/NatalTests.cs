using MBExtreme.Core.Notices;
using Xunit;

namespace MBExtreme.Core.Tests;

/// <summary>Promoção de Natal 2026: datas, textos e quem vê a faixa.</summary>
public class NatalTests
{
    private static DateTimeOffset Brt(int year, int month, int day, int hour, int minute = 0) => new(year, month, day, hour, minute, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Natal_vai_de_17_12_as_20h_ate_31_12_as_23h59()
    {
        Assert.Null(BlackFriday.Active(Brt(2026, 12, 17, 19, 59)));
        var start = BlackFriday.Active(Brt(2026, 12, 17, 20));
        Assert.NotNull(start);
        Assert.True(start!.Natal);
        Assert.Equal(50, start.Percent);
        Assert.True(BlackFriday.Active(Brt(2026, 12, 31, 23, 59))!.Natal);
        Assert.Null(BlackFriday.Active(Brt(2027, 1, 1, 0)));
    }

    [Fact]
    public void Natal_tem_pacote_de_60_por_cento_e_tres_meses_de_indicacao()
    {
        var p = BlackFriday.Active(Brt(2026, 12, 20, 12))!;
        Assert.Equal(60, p.BulkPercent);
        Assert.Equal(5, p.BulkSeats);
        Assert.Equal(3, p.ReferralMonths);
        Assert.Equal("50% OFF no 1º mês ou no 1º ano", p.Offer);
        Assert.Equal("50% OFF no 1º mês ou no 1º ano · indique e ganhe +3 meses", p.StripText);
        Assert.Contains("60% OFF", p.NoticeText);
        Assert.Contains("+3 meses", p.NoticeText);
        Assert.Contains("Até 31/12", p.NoticeText);
        Assert.Equal("natal-2026", BlackFriday.NoticeId(p));
    }

    [Fact]
    public void Black_Friday_continua_so_no_anual()
    {
        var bf = BlackFriday.Active(Brt(2026, 11, 25, 12))!;
        Assert.False(bf.Natal);
        Assert.Equal("40% OFF no plano anual · 1º ano", bf.Offer);
        Assert.Equal(bf.Offer, bf.StripText);
        Assert.Equal("black-friday-2026-40", BlackFriday.NoticeId(bf));
    }

    [Fact]
    public void No_Natal_quem_ja_paga_o_anual_tambem_ve_a_faixa()
    {
        var now = Brt(2026, 12, 20, 12);
        var natal = BlackFriday.Active(now);
        var annualEnd = now.AddDays(300);
        Assert.True(BlackFriday.ShouldShow(natal, paid: true, annualEnd, noEndDate: false, now));
        Assert.True(BlackFriday.ShouldShow(natal, paid: false, null, noEndDate: false, now));
        Assert.False(BlackFriday.ShouldShow(natal, paid: true, null, noEndDate: true, now));   // chave de cortesia sem vencimento
        // na Black Friday, quem paga o anual não vê
        var bfNow = Brt(2026, 11, 25, 12);
        Assert.False(BlackFriday.ShouldShow(BlackFriday.Active(bfNow), paid: true, bfNow.AddDays(300), noEndDate: false, bfNow));
    }
}
