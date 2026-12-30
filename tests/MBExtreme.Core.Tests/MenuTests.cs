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
    public void Administrador_tem_as_abas_em_ordem_alfabetica_e_fica_fora_do_suporte()
    {
        var tabs = MBExtreme.UI.NavigationMap.Hubs["admin"];
        Assert.Equal(new[] { "admin-site", "admin-live" }, tabs.Select(t => t.Key));
        Assert.Equal(tabs.Select(t => t.Title).OrderBy(t => t, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true)), tabs.Select(t => t.Title));
        // o atendimento é do plano Técnico, junto das outras ferramentas de quem conserta PC
        Assert.Equal("hub-format", MBExtreme.UI.NavigationMap.HubOf("service"));
        Assert.Equal(MBExtreme.Core.Licensing.FeaturePolicy.Tecnico, MBExtreme.Core.Licensing.FeaturePolicy.RequiredPlan("service"));
        Assert.Contains(MBExtreme.UI.NavigationMap.Sidebar.SelectMany(s => s.Items), i => i.Key == "admin");
    }
}
