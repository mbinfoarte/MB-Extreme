using MBExtreme.Core.Licensing;
using MBExtreme.Core.NetDiag;
using Xunit;

namespace MBExtreme.Core.Tests;

public class MenuRedeTests
{
    [Fact]
    public void Visao_geral_primeiro_alfabetica_no_meio_e_relatorios_no_fim()
    {
        Assert.Equal(
            new[] { "Visão geral", "Otimizações de rede", "Ping dos jogos", "Ping e rotas", "Rede local e conflitos", "Reparação", "Relatórios e histórico" },
            NetCenterMenu.Sections.Select(s => s.Title));
    }

    [Theory]
    [InlineData("netanalyzer", "pingroute")]
    [InlineData("route", "pingroute")]
    [InlineData("dns", "dns")]
    [InlineData("speedtest", "speedtest")]
    [InlineData("wifi", "wifi")]
    [InlineData("lan", "lan")]
    [InlineData("qualquer", "overview")]
    public void Chaves_antigas_abrem_a_secao_certa(string key, string section) => Assert.Equal(section, NetCenterMenu.SectionOf(key));

    [Theory]
    [InlineData("dns", "overview")]
    [InlineData("wifi", "overview")]
    [InlineData("speedtest", "overview")]
    [InlineData("route", "pingroute")]
    public void Telas_de_dentro_acendem_a_visao_geral(string key, string menu) => Assert.Equal(menu, NetCenterMenu.MenuKeyOf(key));

    [Fact]
    public void Ping_e_rotas_fica_no_tecnico() => Assert.Equal(FeaturePolicy.Tecnico, NetCenterAccess.SectionPlan("pingroute"));

    private static DnsCheck C(string resolver, double? ms) => new(resolver, "www.google.com", ms is not null, ms, "");

    [Fact]
    public void Dns_em_uso_e_os_dois_mais_rapidos()
    {
        var r = DnsSuite.Evaluate(new[] { C("Quad9 (9.9.9.9)", 32), C("Cloudflare (1.1.1.1)", 12), C("Google (8.8.8.8)", 15) }, null, null, false, null);
        var s = DnsLive.From(r, new[] { "9.9.9.9" });
        Assert.Equal("Quad9", s.Current!.Name);
        Assert.Equal(new[] { "Cloudflare", "Google" }, s.Best.Select(b => b.Name));
        Assert.False(s.CurrentIsBest);
        Assert.Contains("20 ms mais rápido", DnsLive.Advice(s));
    }

    [Fact]
    public void Dns_que_ja_e_o_mais_rapido()
    {
        var r = DnsSuite.Evaluate(new[] { C("Cloudflare (1.1.1.1)", 10), C("Google (8.8.8.8)", 15), C("Quad9 (9.9.9.9)", null) }, null, null, false, null);
        var s = DnsLive.From(r, new[] { "1.1.1.1" });
        Assert.True(s.CurrentIsBest);
        Assert.Equal("Você já usa o DNS mais rápido agora.", DnsLive.Advice(s));
    }

    [Fact]
    public void Sem_resposta_nenhuma()
    {
        var r = DnsSuite.Evaluate(new[] { C("Google (8.8.8.8)", null) }, null, null, false, null);
        var s = DnsLive.From(r, new[] { "8.8.8.8" });
        Assert.Null(s.Current);
        Assert.Empty(s.Best);
        Assert.StartsWith("Nenhum servidor", DnsLive.Advice(s));
        Assert.Equal(("Roteador", "192.168.0.1"), DnsLive.Split("Roteador (192.168.0.1)"));
    }
}
