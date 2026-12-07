using MBExtreme.Core.Diagnostics;
using Xunit;

namespace MBExtreme.Core.Tests;

public class RodaSaudeTests
{
    private static IDiagnosticCheck Check(string id, string title, CheckDepth depth = CheckDepth.Quick) =>
        new DelegateCheck(id, title, depth, _ => Array.Empty<Finding>());

    private static CheckRun Run(CheckStatus status, params Finding[] findings) =>
        new("x", "Teste", CheckDepth.Quick, status, "", TimeSpan.Zero, findings);

    private static readonly ISet<string> None = new HashSet<string>();

    [Fact]
    public void Nomes_curtos_para_as_verificacoes_conhecidas()
    {
        Assert.Equal("Pontos de restauração", HealthWheel.ShortTitle("restore", "Proteção do Sistema (pontos de restauração)"));
        Assert.Equal("Início com o Windows", HealthWheel.ShortTitle("startup", "Programas que abrem com o Windows"));
        Assert.Equal("Verificação nova", HealthWheel.ShortTitle("nova", "Verificação nova"));
    }

    [Fact]
    public void Ordem_alfabetica_so_com_as_rapidas()
    {
        var order = HealthWheel.Order(new[]
        {
            Check("windows-update", "Windows Update"),
            Check("deep-sfc", "Arquivos do sistema (SFC)", CheckDepth.Deep),
            Check("tweaks", "Ajustes recomendados"),
            Check("clock", "Data e hora do Windows"),
            Check("junk", "Arquivos temporários e cache"),
        });
        Assert.Equal(new[] { "tweaks", "junk", "clock", "windows-update" }, order.Select(c => c.Id));
    }

    [Fact]
    public void Situacao_de_cada_verificacao()
    {
        var bad = new Finding("a", "Antivírus desligado", "", Severity.Problem);
        var warn = new Finding("b", "2,9 GB em arquivos descartáveis", "", Severity.Warning);
        Assert.Equal(WheelState.Bad, HealthWheel.StateOf(Run(CheckStatus.Done, warn, bad), None));
        Assert.Equal("Antivírus desligado", HealthWheel.StatusOf(Run(CheckStatus.Done, warn, bad), None));
        Assert.Equal(WheelState.Attention, HealthWheel.StateOf(Run(CheckStatus.Done, warn), None));
        Assert.Equal(WheelState.Ok, HealthWheel.StateOf(Run(CheckStatus.Done), None));
        Assert.Equal("Tudo certo", HealthWheel.StatusOf(Run(CheckStatus.Done), None));
        Assert.Equal(WheelState.Unverified, HealthWheel.StateOf(Run(CheckStatus.Unavailable), None));
        Assert.Equal("Não verificado", HealthWheel.StatusOf(Run(CheckStatus.Error), None));
    }

    [Fact]
    public void Item_ignorado_fica_verde_e_avisa()
    {
        var bad = new Finding("a", "Antivírus desligado", "", Severity.Problem);
        var ignored = new HashSet<string> { "a" };
        Assert.Equal(WheelState.Ok, HealthWheel.StateOf(Run(CheckStatus.Done, bad), ignored));
        Assert.Equal("Ignorado", HealthWheel.StatusOf(Run(CheckStatus.Done, bad), ignored));
    }

    [Fact]
    public void Texto_comprido_e_cortado()
    {
        Assert.Equal("curto", HealthWheel.Trim("curto", 30));
        string cut = HealthWheel.Trim("um texto bem comprido que não cabe na roda", 20);
        Assert.Equal(20, cut.Length);
        Assert.EndsWith("…", cut);
    }

    [Fact]
    public void Doze_itens_em_volta_do_centro_no_sentido_do_relogio()
    {
        const double w = 1000, h = 600;
        var spots = HealthWheel.Place(12, w, h);
        var (cx, cy) = HealthWheel.Center(w, h);
        Assert.Equal(12, spots.Count);
        Assert.True(spots[0].Vertical && spots[0].Y < cy && spots[0].X == cx);   // topo
        Assert.True(spots[6].Vertical && spots[6].Y > cy && spots[6].X == cx);   // embaixo
        for (int i = 1; i <= 5; i++) Assert.True(spots[i].X > cx && spots[i].LabelSide == 1);
        for (int i = 7; i <= 11; i++) Assert.True(spots[i].X < cx && spots[i].LabelSide == -1);
        for (int i = 1; i < 5; i++) Assert.True(spots[i + 1].Y > spots[i].Y);   // direita desce
        for (int i = 7; i < 11; i++) Assert.True(spots[i + 1].Y < spots[i].Y);  // esquerda sobe
        Assert.Equal(w - spots[1].X, spots[7].X, 3);                            // simétrico
        Assert.All(spots, s => Assert.InRange(s.Y, 0, h));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(15)]
    public void Qualquer_quantidade_de_itens_cabe(int count)
    {
        var spots = HealthWheel.Place(count, 900, 600);
        Assert.Equal(count, spots.Count);
        Assert.All(spots, s => { Assert.InRange(s.X, 0, 900); Assert.InRange(s.Y, 0, 600); });
    }
}
