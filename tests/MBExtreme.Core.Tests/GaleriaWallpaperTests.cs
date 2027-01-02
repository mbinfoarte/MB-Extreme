using MBExtreme.Core.Wallpaper;
using Xunit;

namespace MBExtreme.Core.Tests;

/// <summary>Galeria de wallpapers do MB Extreme (4K, feitos no Canva) lida do repositório de downloads.</summary>
public class GaleriaWallpaperTests
{
    [Fact]
    public void Le_a_lista_e_monta_os_enderecos()
    {
        const string json = """
        { "version": 1, "items": [
          { "id": "05-carro-de-corrida", "title": "Carro de corrida", "theme": "Velocidade", "width": 3840, "height": 2160,
            "file": "wallpapers/05-carro-de-corrida.jpg", "thumb": "wallpapers/miniaturas/05-carro-de-corrida.jpg", "bytes": 1111997 } ] }
        """;
        var item = Assert.Single(MbGallery.Parse(json));
        Assert.Equal(("Carro de corrida", 3840), (item.Title, item.Width));
        Assert.Equal("https://raw.githubusercontent.com/mbinfoarte/MB-Extreme-Download/main/wallpapers/05-carro-de-corrida.jpg", MbGallery.UrlOf(item.File));
    }

    [Theory]
    [InlineData("wallpapers/a.jpg", true)]
    [InlineData("wallpapers/miniaturas/a-1.png", true)]
    [InlineData("wallpapers/../config/canal.json", false)]
    [InlineData("https://outro.site/a.jpg", false)]
    [InlineData("wallpapers\\a.jpg", false)]
    [InlineData("wallpapers/a.exe", false)]
    [InlineData("outra/a.jpg", false)]
    public void So_aceita_imagens_dentro_da_pasta_da_galeria(string path, bool ok) => Assert.Equal(ok, MbGallery.IsSafePath(path));

    [Fact]
    public void Lista_estragada_ou_com_caminho_perigoso_nao_quebra()
    {
        Assert.Empty(MbGallery.Parse("isto não é json"));
        Assert.Empty(MbGallery.Parse("""{ "items": [ { "id": "x", "title": "X", "theme": "", "width": 1, "height": 1, "file": "../x.jpg", "thumb": "wallpapers/t.jpg", "bytes": 0 } ] }"""));
    }
}

/// <summary>Versões por formato de tela (4K, ultrawide e vertical) e a escolha da versão certa para cada monitor.</summary>
public class GaleriaWallpaperFormatosTests
{
    private const string Json = """
    { "version": 2, "items": [
      { "id": "cidade-neon", "title": "Cidade neon", "theme": "Jogos", "width": 3840, "height": 2160,
        "file": "wallpapers/v2/cidade-neon-4k.jpg", "thumb": "wallpapers/v2/miniaturas/cidade-neon.jpg", "bytes": 10,
        "variants": [
          { "kind": "ultrawide", "width": 5120, "height": 2160, "file": "wallpapers/v2/cidade-neon-ultrawide.jpg", "bytes": 20 },
          { "kind": "vertical", "width": 2160, "height": 3840, "file": "wallpapers/v2/cidade-neon-vertical.jpg", "bytes": 30 },
          { "kind": "ruim", "width": 100, "height": 100, "file": "../fora.jpg", "bytes": 1 } ] },
      { "id": "so-vertical", "title": "Controle", "theme": "Jogos", "width": 2160, "height": 3840,
        "file": "wallpapers/v2/controle-vertical.jpg", "thumb": "wallpapers/v2/miniaturas/controle-v.jpg", "bytes": 5 } ] }
    """;

    [Theory]
    [InlineData(3440, 1440, "ultrawide")]
    [InlineData(2560, 1080, "ultrawide")]
    [InlineData(1920, 1080, "4k")]
    [InlineData(3840, 2160, "4k")]
    [InlineData(1440, 2560, "vertical")]
    [InlineData(1080, 1920, "vertical")]
    public void Escolhe_o_formato_de_cada_monitor(int w, int h, string kind)
    {
        var item = MbGallery.Parse(Json)[0];
        Assert.Equal(kind, MbGallery.Pick(item, w, h).Kind);
    }

    [Fact]
    public void Caminho_perigoso_numa_versao_e_descartado_e_versao_antiga_continua_lendo()
    {
        var items = MbGallery.Parse(Json);
        Assert.Equal(3, items[0].AllVariants().Count());
        Assert.DoesNotContain(items[0].AllVariants(), v => v.File.Contains(".."));
        Assert.False(items[0].IsVertical);
        Assert.True(items[1].IsVertical);
        Assert.Equal("wallpapers/v2/controle-vertical.jpg", MbGallery.Pick(items[1], 3440, 1440).File);
    }

    [Fact]
    public void Galeria_mostra_so_4k_nitido_e_sem_repetir_a_versao_em_pe()
    {
        const string json = """
        { "items": [
          { "id": "a", "title": "Zebra", "theme": "", "width": 3840, "height": 2160, "file": "wallpapers/v2/z-4k.jpg", "thumb": "wallpapers/t.jpg", "bytes": 1,
            "variants": [ { "kind": "vertical", "width": 2160, "height": 3840, "file": "wallpapers/v2/z-v.jpg", "bytes": 1 },
                          { "kind": "ultrawide", "width": 2560, "height": 1080, "file": "wallpapers/v2/z-u.jpg", "bytes": 1 } ] },
          { "id": "a-v", "title": "Zebra em pé", "theme": "", "width": 2160, "height": 3840, "file": "wallpapers/v2/z-v.jpg", "thumb": "wallpapers/t.jpg", "bytes": 1 },
          { "id": "b", "title": "Água", "theme": "", "width": 3840, "height": 2160, "file": "wallpapers/v2/a-4k.jpg", "thumb": "wallpapers/t.jpg", "bytes": 1 },
          { "id": "velho", "title": "Ampliado", "theme": "", "width": 3840, "height": 2160, "file": "wallpapers/01-velho.jpg", "thumb": "wallpapers/t.jpg", "bytes": 1 },
          { "id": "hd", "title": "Full HD", "theme": "", "width": 1920, "height": 1080, "file": "wallpapers/v2/hd.jpg", "thumb": "wallpapers/t.jpg", "bytes": 1 } ] }
        """;
        var list = MbGallery.Sharp(MbGallery.Parse(json));
        Assert.Equal(new[] { "Água", "Zebra" }, list.Select(i => i.Title));
        Assert.Equal(new[] { "4k", "vertical" }, list[1].AllVariants().Select(v => v.Kind));   // a ultrawide pequena saiu
    }

    [Theory]
    [InlineData(3840, 2160, true)]
    [InlineData(2160, 3840, true)]
    [InlineData(5120, 2160, true)]
    [InlineData(3440, 1440, false)]
    [InlineData(1920, 1080, false)]
    public void Regra_do_4k(int w, int h, bool ok) => Assert.Equal(ok, WallpaperQuality.Is4K(w, h));

    [Theory]
    [InlineData(2900, 20, 11)]   // ultrawide: muitas colunas
    [InlineData(1500, 20, 5)]
    [InlineData(200, 20, 1)]
    [InlineData(2900, 3, 3)]
    public void Colunas_cabem_na_largura(double width, int items, int columns)
    {
        var (c, w) = MBExtreme.Core.Windows.GridPlan.Fit(width, items, 250, 360, 8);
        Assert.Equal(columns, c);
        Assert.True(w <= 360 && c * w + (c - 1) * 8 <= width + 0.01);
    }
}
