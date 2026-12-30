using System.Globalization;
using System.Text;
using MBExtreme.Core.Setup;
using Xunit;

namespace MBExtreme.Core.Tests;

public class InstaladorMontandoPcTests
{
    [Fact]
    public void As_pecas_entram_na_ordem_da_lista_e_todas_estao_no_lugar_no_fim()
    {
        var order = PcBuildScene.Parts.Select((_, i) => Enumerable.Range(0, 101).First(p => PcBuildScene.IsMounted(i, p))).ToArray();
        Assert.Equal(order.OrderBy(x => x), order);
        Assert.All(order, x => Assert.InRange(x, 5, 100));
        Assert.False(PcBuildScene.IsMounted(0, 0));
    }

    [Fact]
    public void Toda_forma_tem_medida_valida_em_qualquer_momento()
    {
        for (double p = 0; p <= 100; p += .5)
            foreach (var s in PcBuildScene.Build(p, p == 100 ? 1 : 0, p).Concat(PcBuildScene.BuildDownload(p)))
            {
                Assert.True(s.Width >= 0 && s.Height >= 0 && s.Radius >= 0 && s.Thickness >= 0);
                Assert.True(s.Fill >> 24 != 0 || s.Stroke >> 24 == 0 || s.Thickness > 0);
                if (s.Kind == PcShapeKind.Poly) Assert.True(s.Points.Length >= 4 && s.Points.Length % 2 == 0 && s.Points.All(double.IsFinite));
            }
    }

    [Fact]
    public void No_fim_nao_sobra_contorno_tracejado() => Assert.DoesNotContain(PcBuildScene.Build(100, 1, 3), s => s.Dashed);

    [Fact]
    public void A_porcentagem_da_tela_anda_suave_e_nunca_passa_da_real()
    {
        var p = new SmoothProgress { Speed = 40 };
        p.Report(2, "Preparando");
        p.Report(85, "Copiando os arquivos");
        p.Step(.5);
        Assert.Equal(20, p.Shown, 3);
        Assert.Equal("Preparando", p.Message);
        for (int i = 0; i < 10; i++) p.Step(.5);
        Assert.Equal(85, p.Shown, 3);
        Assert.Equal("Copiando os arquivos", p.Message);
        p.Report(100, "Pronto");
        p.Jump();
        Assert.Equal(100, p.Shown);
        Assert.Equal("Pronto", p.Message);
    }

    /// <summary>Com MB_DESENHO=pasta, grava o desenho em SVG para olhar fora do Windows.</summary>
    [Fact]
    public void Grava_o_desenho_quando_pedido()
    {
        if (Environment.GetEnvironmentVariable("MB_DESENHO") is not { Length: > 0 } folder) return;
        foreach (int p in new[] { 0, 8, 22, 40, 55, 62, 71, 90, 100 }) File.WriteAllText(Path.Combine(folder, $"m{p:000}.svg"), Svg(PcBuildScene.Build(p, p == 100 ? 1 : 0, 1.3)));
        foreach (int p in new[] { 0, 62, 100 }) File.WriteAllText(Path.Combine(folder, $"d{p:000}.svg"), Svg(PcBuildScene.BuildDownload(p)));
    }

    private static string Svg(IEnumerable<PcShape> shapes)
    {
        var o = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 340 400' width='510' height='600'><rect width='340' height='400' fill='#0b0b0c'/>");
        int n = 0;
        static string C(uint c) => c >> 24 == 0 ? "none" : $"#{c & 0xFFFFFF:X6}{c >> 24:X2}";
        foreach (var s in shapes)
        {
            string paint = FormattableString.Invariant($"fill='{C(s.Fill)}' stroke='{C(s.Stroke)}' stroke-width='{s.Thickness}' stroke-linejoin='round'") + (s.Dashed ? FormattableString.Invariant($" stroke-dasharray='{3 * s.Thickness}'") : "");
            o.Append(s.Kind switch
            {
                PcShapeKind.Rect => FormattableString.Invariant($"<rect x='{s.X}' y='{s.Y}' width='{s.Width}' height='{s.Height}' rx='{s.Radius}' {paint}/>"),
                PcShapeKind.Circle => FormattableString.Invariant($"<circle cx='{s.X}' cy='{s.Y}' r='{s.Radius}' {paint}/>"),
                PcShapeKind.Glow => FormattableString.Invariant($"<radialGradient id='g{++n}'><stop stop-color='{C(s.Fill)}'/><stop offset='1' stop-color='{C(s.Fill | 0xFF000000)}' stop-opacity='0'/></radialGradient><circle cx='{s.X}' cy='{s.Y}' r='{s.Radius}' fill='url(#g{n})'/>"),
                PcShapeKind.Text => FormattableString.Invariant($"<text x='{s.X}' y='{s.Y + 4}' text-anchor='middle' font-family='sans-serif' font-weight='bold' font-size='{s.Radius}' fill='{C(s.Fill)}'>{s.Text}</text>"),
                _ => $"<{(s.Closed ? "polygon" : "polyline")} points='{string.Join(' ', s.Points.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)))}' {paint}/>",
            });
        }
        return o.Append("</svg>").ToString();
    }
}
