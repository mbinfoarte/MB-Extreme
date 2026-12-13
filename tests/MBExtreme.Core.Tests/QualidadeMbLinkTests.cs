using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class QualidadeMbLinkTests
{
    [Fact]
    public void CaboGigaSugereMaxima() => Assert.Equal(2, LinkQuality.Suggest(new LinkConnection(true, false, 1_000_000_000, "Ethernet")));

    [Fact]
    public void CaboCemSugereEquilibrada() => Assert.Equal(1, LinkQuality.Suggest(new LinkConnection(true, false, 100_000_000, "Ethernet")));

    [Fact]
    public void WifiComumSugereLeve() => Assert.Equal(0, LinkQuality.Suggest(new LinkConnection(false, true, 300_000_000, "Wi-Fi")));

    [Fact]
    public void WifiRapidoSugereEquilibrada() => Assert.Equal(1, LinkQuality.Suggest(new LinkConnection(false, true, 1_200_000_000, "Wi-Fi")));

    [Fact]
    public void SemInformacaoFicaNoMeio() => Assert.Equal(1, LinkQuality.Suggest(null));

    [Fact]
    public void Descricao()
    {
        Assert.Equal("Cabo de rede de 1 Gbps", LinkQuality.Describe(new LinkConnection(true, false, 1_000_000_000, "E")));
        Assert.Equal("Wi-Fi de 300 Mbps", LinkQuality.Describe(new LinkConnection(false, true, 300_000_000, "W")));
        Assert.NotNull(LinkQuality.Advice(new LinkConnection(false, true, 300_000_000, "W")));
        Assert.Null(LinkQuality.Advice(new LinkConnection(true, false, 1_000_000_000, "E")));
    }

    [Fact]
    public void LinhaDeEnvio()
    {
        Assert.Equal("Enviando para PC-LIVE · 40 Mbps · tudo certo", LinkQuality.SendingLine("PC-LIVE", 40_100, 1.0, true));
        Assert.Contains("atrasando", LinkQuality.SendingLine("PC-LIVE", 40_000, 0.7, true));
        Assert.Contains("começando", LinkQuality.SendingLine("PC-LIVE", 0, 0, false));
    }
}
