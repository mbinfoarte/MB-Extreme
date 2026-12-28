using MBExtreme.Core.Diagnostics;
using MBExtreme.Core.Settings;
using Xunit;

namespace MBExtreme.Core.Tests;

public class WidgetTests
{
    private static readonly ScreenRect Work = new(0, 0, 1920, 1040);

    [Fact]
    public void Painel_AbreParaCima_ENuncaCobreABarra()
    {
        var (x, y) = WidgetLayout.Panel(new ScreenRect(1400, 1046, 1700, 1074), Work, 316, 200, 8);
        Assert.Equal(1384, x);
        Assert.Equal(838, y);   // encostado na barra: 1046 - 8 - 200
        foreach (double top in new[] { 0d, 100, 500, 900, 1046 })
        {
            var (_, t) = WidgetLayout.Panel(new ScreenRect(10, top, 300, top + 28), Work, 316, 200, 8);
            Assert.InRange(t, Work.Top, Work.Bottom - 200);
        }
    }

    [Fact]
    public void Painel_SemEspacoEmCima_AbreParaBaixo_EDentroDaTela()
    {
        var (x, y) = WidgetLayout.Panel(new ScreenRect(8, 8, 200, 36), Work, 316, 200, 8);
        Assert.Equal(0, x);
        Assert.Equal(44, y);
    }

    [Fact]
    public void Barra_UsaOEspacoMaisPertoDoRelogio()
    {
        // ícones à esquerda e o botão Widgets do Windows perto do relógio
        var gap = WidgetLayout.FreeGap(0, 1700, new[] { (0d, 48d), (48d, 500d), (1650d, 1700d) }, 300);
        Assert.Equal((500, 1650), gap);
        // um vão pequeno perto do relógio não serve quando há outro maior
        Assert.Equal((500, 1500), WidgetLayout.FreeGap(0, 1700, new[] { (0d, 500d), (1500d, 1650d) }, 300));
        // ícones no centro
        Assert.Equal((1200, 1700), WidgetLayout.FreeGap(0, 1700, new[] { (700d, 1200d) }, 300));
    }

    [Fact]
    public void Barra_Cheia_DaOMaiorVao_ENaoQuebra()
    {
        Assert.Equal((900, 1000), WidgetLayout.FreeGap(0, 1000, new[] { (0d, 900d) }, 300));
        var none = WidgetLayout.FreeGap(0, 1000, new[] { (0d, 1000d) }, 300);
        Assert.Equal(0, none.Right - none.Left);
    }

    [Fact]
    public void Barra_DoWindows11_NaoCobreIconesNemRelogio()
    {
        // medidas da foto do Windows de teste: tela de 1024, Iniciar em 250, último ícone até 730, relógio em 790
        var buttons = new[] { (250d, 280d), (290d, 510d), (515d, 555d), (690d, 730d) };
        var all = new[] { "saude", "ram", "cpu", "rede" };
        var gap = WidgetLayout.FreeGap(0, 790, buttons, 336);
        var fit = WidgetLayout.Fit(all, gap.Right - gap.Left - 48);
        double width = WidgetLayout.WidthOf(fit) + 36, left = gap.Right - 6 - width;
        Assert.True(left >= gap.Left);
        Assert.DoesNotContain(buttons, b => left < b.Item2 && left + width > b.Item1);
        Assert.Equal(new[] { "saude", "ram", "cpu" }, fit);
    }

    [Fact]
    public void Itens_SaemDoFim_QuandoFaltaEspaco()
    {
        var all = WidgetLayout.Items.Select(i => i.Key).ToList();
        Assert.Equal(all, WidgetLayout.Fit(all, 1000));
        Assert.Equal(new[] { "saude", "ram" }, WidgetLayout.Fit(all, 115));
        Assert.Equal(new[] { "saude" }, WidgetLayout.Fit(all, 0));
        Assert.Empty(WidgetLayout.Fit(new[] { "inventado" }, 1000));
    }

    [Fact]
    public void Cantos_FicamDentroDaAreaLivre()
    {
        Assert.Equal((8, 8), WidgetLayout.InCorner(Work, "se", 300, 28, 8));
        Assert.Equal((1612, 8), WidgetLayout.InCorner(Work, "sd", 300, 28, 8));
        Assert.Equal((8, 1004), WidgetLayout.InCorner(Work, "ie", 300, 28, 8));
        Assert.Equal((1612, 1004), WidgetLayout.InCorner(Work, null, 300, 28, 8));
        Assert.Equal((1620, 1012), WidgetLayout.Inside(Work, 5000, 5000, 300, 28));
    }

    [Fact]
    public void TelaCheia_SoQuandoCobreOMonitorTodo()
    {
        var monitor = new ScreenRect(0, 0, 1920, 1080);
        Assert.True(WidgetLayout.Covers(monitor, monitor));
        Assert.False(WidgetLayout.Covers(Work, monitor));
    }

    [Fact]
    public void Configuracao_ComecaNaBarra_ENotaNaoVaiParaANuvem()
    {
        var s = new AppSettings();
        Assert.Equal("barra", s.WidgetMode);
        Assert.Equal("barra", WidgetLayout.Mode("qualquer"));
        Assert.Contains("saude", s.WidgetItems);
        Assert.DoesNotContain("disco", s.WidgetItems);
        Assert.False(CloudBackup.Allowed("LastHealthScore"));
        Assert.False(CloudBackup.Allowed("LastHealthUtc"));
        Assert.True(CloudBackup.Allowed("WidgetMode"));
    }

    [Fact]
    public void Nota_DoHistorico_UsaOsMesmosPesos()
    {
        var s = new DiagnosticSummary(DateTimeOffset.Now, TimeSpan.Zero, false, 1, 1, 2, 9, Array.Empty<string>());
        Assert.Equal(53, HealthScore.Of(s));
    }
}
