using MBExtreme.Core.Notices;
using Xunit;

namespace MBExtreme.Core.Tests;

/// <summary>Promoção de verão 2027: as mesmas datas e o mesmo desconto do site.</summary>
public class VeraoTests
{
    private static DateTimeOffset Brt(int month, int day, int hour, int minute = 0) => new(2027, month, day, hour, minute, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Verao_vai_de_05_01_ate_31_01()
    {
        Assert.Null(BlackFriday.Active(Brt(1, 4, 23, 59)));
        Assert.True(BlackFriday.Active(Brt(1, 5, 0))!.Verao);
        Assert.True(BlackFriday.Active(Brt(1, 31, 23, 59))!.Verao);
        Assert.Null(BlackFriday.Active(Brt(2, 1, 0)));
    }

    [Fact]
    public void Verao_diz_20_por_cento_no_plano_de_1_ano()
    {
        var p = BlackFriday.Active(Brt(1, 15, 12))!;
        Assert.False(p.Natal);
        Assert.Equal("20% OFF no plano de 1 ano", p.StripText);
        Assert.Contains("20% de desconto no plano de 1 ano, até 31/01", p.NoticeText);
        Assert.Equal("verao-2027", BlackFriday.NoticeId(p));
        Assert.NotEqual("natal-2026", BlackFriday.NoticeId(p));
    }

    [Fact]
    public void Quem_ja_tem_o_plano_de_1_ano_nao_ve_a_faixa()
    {
        var now = Brt(1, 15, 12);
        var p = BlackFriday.Active(now);
        Assert.False(BlackFriday.ShouldShow(p, paid: true, now.AddDays(300), noEndDate: false, now));
        Assert.True(BlackFriday.ShouldShow(p, paid: true, now.AddDays(20), noEndDate: false, now));
        Assert.True(BlackFriday.ShouldShow(p, paid: false, null, noEndDate: false, now));
    }
}
