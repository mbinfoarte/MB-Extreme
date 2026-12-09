using System.Globalization;
using MBExtreme.Core.Apps;
using MBExtreme.Core.Diagnostics;
using Xunit;

namespace MBExtreme.Core.Tests;

public class ProgramasRodaTests
{
    private static WingetApp App(string id, string name) => new(name, id, "1.0", "2.0");

    [Fact]
    public void Tipos_em_ordem_alfabetica_com_Outros_no_fim()
    {
        var titles = ProgramUpdates.Categories.Select(c => c.Title).ToList();
        Assert.Equal("Outros", titles[^1]);
        var head = titles.Take(titles.Count - 1).ToList();
        Assert.Equal(head.OrderBy(t => t, StringComparer.Create(new CultureInfo("pt-BR"), CompareOptions.IgnoreCase)), head);
        Assert.Equal(titles.Count, ProgramUpdates.Categories.Select(c => c.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("Bambulab.Bambustudio", "Bambu Studio", "criacao")]
    [InlineData("Craft.CADCraft", "CADCraft", "criacao")]
    [InlineData("Craft.PhotoCraft", "PhotoCraft", "criacao")]
    [InlineData("Figma.Figma", "Figma", "criacao")]
    [InlineData("ClickUp.ClickUp", "ClickUp", "documentos")]
    [InlineData("Craft.PdfCraft", "PdfCraft", "documentos")]
    [InlineData("Craft.WordCraft", "WordCraft", "documentos")]
    [InlineData("Git.Git", "Git", "programacao")]
    [InlineData("Muse.MuseHub", "MuseHub", "video")]
    [InlineData("Craft.SoundCraft", "SoundCraft", "video")]
    [InlineData("ElectronicArts.EADesktop", "EA app", "jogos")]
    [InlineData("Microsoft.Edge", "Microsoft Edge", "navegadores")]
    [InlineData("Microsoft.VCRedist.2015+.x64", "Microsoft Visual C++ 2015-2022 Redistributable", "utilitarios")]
    [InlineData("Fabricante.Desconhecido", "Programa Qualquer", "outros")]
    public void Tipo_pelo_nome(string id, string name, string expected) =>
        Assert.Equal(expected, ProgramUpdates.CategoryIdOf(App(id, name), Array.Empty<CatalogApp>()));

    [Fact]
    public void Catalogo_do_MB_vem_antes_do_nome()
    {
        var catalog = new[] { new CatalogApp("Foo.Bar", "Foo", "x", "Compactadores") };
        Assert.Equal("utilitarios", ProgramUpdates.CategoryIdOf(App("Foo.Bar", "Foo Photo"), catalog));
    }

    [Fact]
    public void Situacao_de_cada_tipo_e_ordem_da_atualizacao()
    {
        var apps = new[] { App("Git.Git", "Git"), App("Craft.PdfCraft", "PdfCraft"), App("Craft.WordCraft", "WordCraft") };
        var none = Array.Empty<CatalogApp>();

        var before = ProgramUpdates.Build(apps, searched: false, none);
        Assert.All(before, s => Assert.Equal(("Não verificado", WheelState.Pending), (s.Status, s.State)));

        var after = ProgramUpdates.Build(apps, searched: true, none);
        Assert.Equal(("2 atualizações", WheelState.Attention), Pick(after, "documentos"));
        Assert.Equal(("1 atualização", WheelState.Attention), Pick(after, "programacao"));
        Assert.Equal(("Em dia", WheelState.Ok), Pick(after, "jogos"));

        var plan = ProgramUpdates.Plan(apps, none);
        Assert.Equal(new[] { "documentos", "programacao" }, plan.Select(p => p.Category.Id));
        Assert.Equal(new[] { "PdfCraft", "WordCraft" }, plan[0].Items.Select(a => a.Name));
    }

    [Fact]
    public void Textos_do_andamento_e_do_resultado()
    {
        Assert.Equal("Atualizando 2 de 5", ProgramUpdates.Progress(2, 5));
        Assert.Equal(("Atualizado", WheelState.Ok), ProgramUpdates.Result(3, 0));
        Assert.Equal(("1 não atualizou", WheelState.Bad), ProgramUpdates.Result(2, 1));
        Assert.Equal(("2 não atualizaram", WheelState.Bad), ProgramUpdates.Result(0, 2));
        Assert.Equal("Todos os programas estão em dia.", ProgramUpdates.Summary(Array.Empty<WingetApp>()));
    }

    private static (string, WheelState) Pick(IReadOnlyList<ProgramCategorySummary> list, string id)
    {
        var s = list.Single(x => x.Category.Id == id);
        return (s.Status, s.State);
    }
}
