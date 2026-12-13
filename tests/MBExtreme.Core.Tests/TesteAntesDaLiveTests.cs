using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class TesteAntesDaLiveTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 20, 0, 0);

    [Fact]
    public void PrimeiraVezTesta() => Assert.True(PreLiveTest.NeedsTest(null, Now));

    [Fact]
    public void TesteRecenteVale() => Assert.False(PreLiveTest.NeedsTest(Now.AddHours(-2), Now));

    [Fact]
    public void TesteAntigoRepete() => Assert.True(PreLiveTest.NeedsTest(Now.AddHours(-7), Now));

    [Fact]
    public void InternetFracaBaixaATaxa() => Assert.Equal(6, PreLiveTest.ChooseCap(10, 160, 0, 8));

    [Fact]
    public void LimiteMenorDaPessoaFica() => Assert.Equal(4, PreLiveTest.ChooseCap(50, 160, 4, 8));

    [Fact]
    public void NaoPassaDoMaximoDaPlataforma() => Assert.Equal(8, PreLiveTest.ChooseCap(100, 160, 0, 8));

    [Fact]
    public void SemMedidaNaoMuda() => Assert.Equal(5, PreLiveTest.ChooseCap(0, 160, 5, 8));
}
