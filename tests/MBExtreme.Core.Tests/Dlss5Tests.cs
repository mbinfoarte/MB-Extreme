using MBExtreme.Core.Games;
using Xunit;

namespace MBExtreme.Core.Tests;

public class Dlss5Tests
{
    [Theory]
    [InlineData("32.0.16.2114", 621.14)]
    [InlineData("32.0.15.7283", 572.83)]
    [InlineData("31.0.15.0214", 502.14)]
    [InlineData("621.47", 621.47)]
    public void Le_a_versao_do_driver_NVIDIA(string windows, double expected) => Assert.Equal((decimal)expected, Dlss5.DriverNumber(windows));

    [Theory]
    [InlineData(null)]
    [InlineData("—")]
    [InlineData("32.0.x.1")]
    public void Driver_que_nao_da_para_ler_fica_sem_numero(string? windows) => Assert.Null(Dlss5.DriverNumber(windows));

    [Theory]
    [InlineData("NVIDIA GeForce RTX 5070", "32.0.16.2114", Dlss5State.Ready)]
    [InlineData("NVIDIA GeForce RTX 5070 Laptop GPU", "32.0.16.1664", Dlss5State.OldDriver)]
    [InlineData("NVIDIA GeForce RTX 5070", "", Dlss5State.OldDriver)]
    [InlineData("NVIDIA GeForce RTX 4070", "32.0.16.2114", Dlss5State.Later)]
    [InlineData("NVIDIA GeForce RTX 3060", "32.0.16.2114", Dlss5State.NotSupported)]
    [InlineData("AMD Radeon RX 9070 XT", "32.0.1.1", Dlss5State.NotSupported)]
    [InlineData(null, null, Dlss5State.NotSupported)]
    public void Diz_se_a_placa_aceita(string? gpu, string? driver, Dlss5State expected) =>
        Assert.Equal(expected, Dlss5.StateFor(Dlss5.Find("Hogwarts Legacy", null)!, gpu, driver));

    [Fact]
    public void Cada_jogo_tem_o_seu_driver()
    {
        Assert.Equal(Dlss5State.Ready, Dlss5.StateFor(Dlss5.Find("NBA 2K27", null)!, "RTX 5080", "32.0.16.1664"));
        Assert.Equal(Dlss5State.OldDriver, Dlss5.StateFor(Dlss5.Find("Where Winds Meet", null)!, "RTX 5080", "32.0.16.2114"));
    }

    [Theory]
    [InlineData("War Thunder", null, "warthunder")]
    [InlineData("outro nome", "aces", "warthunder")]
    [InlineData("NBA 2K26", "NBA2K26.exe", null)]
    [InlineData("Fortnite", "FortniteClient-Win64-Shipping.exe", null)]
    [InlineData(null, null, null)]
    public void Acha_so_os_jogos_com_DLSS5(string? name, string? exe, string? key) => Assert.Equal(key, Dlss5.Find(name, exe)?.Key);

    [Fact]
    public void Conclusao_so_sai_das_duas_medicoes()
    {
        Assert.Null(Dlss5.Verdict(112, null));
        Assert.Null(Dlss5.Verdict(0, 50));
        Assert.Equal("Ligado, o jogo ficou 30% mais lento, mas ainda acima de 60 FPS.", Dlss5.Verdict(112, 78));
        Assert.Contains("caiu abaixo de 60 FPS", Dlss5.Verdict(80, 50));
        Assert.DoesNotContain("caiu", Dlss5.Verdict(50, 30));
        Assert.Contains("praticamente igual", Dlss5.Verdict(100, 99));
    }
}
