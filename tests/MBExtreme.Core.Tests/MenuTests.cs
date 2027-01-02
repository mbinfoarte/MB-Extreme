using System.Text.RegularExpressions;
using MBExtreme.UI;
using Xunit;

namespace MBExtreme.Core.Tests;

public class MenuTests
{
    [Fact]
    public void Chaves_do_menu_nao_se_repetem_nem_entre_modulos_e_paginas()
    {
        var modules = NavigationMap.Modules.Select(m => m.Key).ToList();
        var pages = NavigationMap.Modules.SelectMany(m => m.Tiles).Select(t => t.Key).ToList();
        Assert.Equal(modules.Count, modules.Distinct().Count());
        Assert.Equal(pages.Count, pages.Distinct().Count());
        // se um módulo tiver a mesma chave de uma página, o clique na página reabre o menu do módulo e "não acontece nada" (bug real da beta-32)
        Assert.Empty(modules.Intersect(pages));
    }

    [Fact]
    public void Todo_modulo_tem_pelo_menos_uma_pagina_e_todo_texto_esta_preenchido()
    {
        foreach (var module in NavigationMap.Modules)
        {
            Assert.NotEmpty(module.Tiles);
            Assert.False(string.IsNullOrWhiteSpace(module.Title));
            Assert.All(module.Tiles, t => { Assert.False(string.IsNullOrWhiteSpace(t.Title)); Assert.False(string.IsNullOrWhiteSpace(t.Description)); });
        }
    }

    private static string? FindFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }

    [Fact]
    public void Toda_pagina_do_menu_tem_uma_tela_criada_pela_janela_principal()
    {
        string? path = FindFile(Path.Combine("src", "MBExtreme.App", "MainWindow.xaml.cs"));
        Assert.NotNull(path);
        string code = File.ReadAllText(path!);
        var missing = NavigationMap.Modules.SelectMany(m => m.Tiles).Select(t => t.Key).Where(k => !code.Contains($"\"{k}\"")).ToList();
        Assert.True(missing.Count == 0, "Páginas sem tela em MainWindow.CreateInner: " + string.Join(", ", missing));
    }

    [Fact]
    public void Estudio_e_vídeos_curtos_ficam_no_mesmo_modulo_e_o_benchmark_reune_os_testes()
    {
        Assert.Equal("studio", NavigationMap.ModuleOf("record")!.Key);
        Assert.Equal("studio", NavigationMap.ModuleOf("shorts")!.Key);
        Assert.Equal("studio", NavigationMap.ModuleOf("studio")!.Key);
        foreach (string page in new[] { "gamefps", "bench", "stress", "compare", "fps", "sysinfo", "hardware", "bios", "netanalyzer" })
            Assert.Equal("test", NavigationMap.ModuleOf(page)!.Key);
    }

    [Fact]
    public void Otimizacao_reune_jogos_e_rede_e_o_windows_reune_dispositivos_ferramentas_e_drivers()
    {
        foreach (string page in new[] { "gamesettings", "tweaks-game", "latency", "dns", "net-tweaks", "cleanup" })
            Assert.Equal("opt", NavigationMap.ModuleOf(page)!.Key);
        foreach (string page in new[] { "devices", "diskmgr", "processes", "software" })
            Assert.Equal("win", NavigationMap.ModuleOf(page)!.Key);
        Assert.Equal(new[] { "gamelibrary", "gameboost", "gameadvisor", "bottleneck" }, NavigationMap.Modules.First(m => m.Key == "games").Tiles.Select(t => t.Key));
    }

    [Fact]
    public void Modulos_ficam_so_com_os_grupos_previstos()
    {
        Assert.Equal(new[] { "opt", "games", "studio", "test", "win", "sup", "lic" }, NavigationMap.Modules.Select(m => m.Key));
    }
}

public class AbasDosModulosTests
{
    [Fact]
    public void TodaAbaTemIconeEFrase()
    {
        foreach (var (hub, tabs) in MBExtreme.UI.NavigationMap.Hubs)
            foreach (var (_, key) in tabs)
            {
                Assert.True(MBExtreme.UI.NavigationMap.TabInfo.ContainsKey(key), $"falta ícone/frase da aba {key} ({hub})");
                var (icon, hint) = MBExtreme.UI.NavigationMap.TabInfo[key];
                Assert.Single(icon);
                Assert.InRange(hint.Length, 3, 32);
            }
        Assert.Equal("Otimizar", MBExtreme.UI.NavigationMap.HubTitle("hub-otimizar").Title);
        Assert.Equal("Limpeza", MBExtreme.UI.NavigationMap.HubTitle("hub-clean").Title);
    }

    [Fact]
    public void Administrador_fica_dentro_da_conta_em_grupos_e_em_ordem_alfabetica()
    {
        var items = MBExtreme.UI.NavigationMap.Areas[^1].Items;
        Assert.Equal("license", items[0].Key);
        Assert.All(items.Skip(1), i => Assert.True(MBExtreme.UI.NavigationMap.IsAdmin(i.Key)));
        Assert.False(MBExtreme.UI.NavigationMap.IsAdmin("license"));
        var pt = StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true);
        Assert.Equal(new[] { "Atendimento", "Clientes", "Dinheiro", "Programa" }, items.Skip(1).Select(i => i.Group).Distinct());
        foreach (var g in items.Skip(1).GroupBy(i => i.Group)) Assert.Equal(g.Select(i => i.Title).OrderBy(t => t, pt), g.Select(i => i.Title));
        // as telas do administrador não aparecem na busca de quem é cliente
        Assert.DoesNotContain(MBExtreme.UI.NavigationMap.Search("chaves de licença"), r => MBExtreme.UI.NavigationMap.IsAdmin(r.Tile.Key));
        // o atendimento é do plano Técnico e fica direto no menu
        Assert.Equal("service", MBExtreme.UI.NavigationMap.SideKeyOf("service"));
        Assert.Equal(MBExtreme.Core.Licensing.FeaturePolicy.Tecnico, MBExtreme.Core.Licensing.FeaturePolicy.RequiredPlan("service"));
    }
}

public class MenuSemAbasEscondidasTests
{
    private static MenuArea Area(string name) => NavigationMap.Areas.Single(a => a.Short == name);

    [Fact]
    public void Manutencao_mostra_a_formatacao_e_o_atendimento_direto_no_menu()
    {
        var items = Area("Manutenção").Items;
        Assert.Equal(new[] { "Cuidar do PC", "Formatação", "Programas", "Técnico" }, items.Select(i => i.Group).Distinct());
        Assert.Equal(new[] { "Backup para formatar", "Criar ISO", "Pós-Formatação", "Reinstalar sem pendrive" }, items.Where(i => i.Group == "Formatação").Select(i => i.Title));
        Assert.Equal("service", items[^1].Key);
        // cada grupo aparece uma vez só, com os itens em ordem alfabética
        var order = StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true);
        Assert.Equal(items.GroupBy(i => i.Group).SelectMany(g => g.OrderBy(i => i.Title, order)).Select(i => i.Key), items.Select(i => i.Key));
    }

    [Fact]
    public void Meu_pc_fica_na_ordem_do_dono_e_sem_personalizacao()
    {
        Assert.Equal("Meu PC", Area("Meu PC").Title);
        Assert.Equal(new[] { "sysinfo", "hardware", "monitor-hz", "win11", "hub-perif", "wallpaper", "rgb", "fans" }, Area("Meu PC").Items.Select(i => i.Key));
    }

    [Fact]
    public void Item_do_menu_nao_esta_tambem_dentro_de_uma_tela_de_abas()
    {
        // senão o clique abriria a tela de abas antiga em vez da ferramenta
        Assert.All(NavigationMap.Sidebar.SelectMany(s => s.Items), i => Assert.Null(NavigationMap.HubOf(i.Key)));
        Assert.Contains(NavigationMap.Search("atendimento"), r => r.Tile.Key == "service");
    }
}
