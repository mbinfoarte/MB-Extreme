using MBExtreme.Core.Games;
using MBExtreme.Core.Settings;
using Xunit;

namespace MBExtreme.Core.Tests;

public class BibliotecaInicioTests
{
    [Theory]
    [InlineData(0.4, "menos de 1 min")]
    [InlineData(35, "35 min")]
    [InlineData(240, "4 h")]
    [InlineData(260, "4 h 20")]
    public void TempoJogado(double minutes, string expected) => Assert.Equal(expected, GameHome.Playtime(minutes));

    [Fact]
    public void ModosMarcamAsOpcoesEVoltamAoDetectar()
    {
        var s = new AppSettings();
        foreach (var p in GameModePresets.All)
        {
            GameModePresets.Apply(s, p);
            Assert.Equal(p.Index, GameModePresets.Detect(s)!.Index);
        }
        s.BoostCloseWindows = true;
        s.BoostSwitchPlan = false;
        Assert.Null(GameModePresets.Detect(s));   // personalizado
    }

    [Fact]
    public void ModosEmOrdemDeForca()
    {
        Assert.Equal(new[] { "Economia", "Desempenho", "Competitivo" }, GameModePresets.All.Select(p => p.Name));
        Assert.False(GameModePresets.All[0].SwitchPlan);
        Assert.True(GameModePresets.All[2].CloseWindows);
    }

    [Fact]
    public void RecentesSoComJogosAbertosEComFpsMedido()
    {
        var games = new[]
        {
            new InstalledGame("a", "God of War", GameLauncher.Steam, "C:\\a", null, null),
            new InstalledGame("b", "Apex Legends", GameLauncher.Steam, "C:\\b", null, null),
            new InstalledGame("c", "Nunca aberto", GameLauncher.Steam, "C:\\c", null, null),
        };
        var settings = new Dictionary<string, GameSettings>
        {
            ["a"] = new() { MinutesPlayed = 240, LastPlayed = new DateTime(2026, 12, 5) },
            ["b"] = new() { MinutesPlayed = 480, LastPlayed = new DateTime(2026, 12, 1) },
            ["c"] = new(),
        };
        var perf = new Dictionary<string, IReadOnlyList<PerfSession>>
        {
            ["a"] = new[] { new PerfSession { StartedAt = new DateTime(2026, 12, 1), AvgFps = 70 }, new PerfSession { StartedAt = new DateTime(2026, 12, 5), AvgFps = 79, Low1Fps = 58 } },
        };
        var list = GameHome.Recent(games, id => settings[id], id => perf.GetValueOrDefault(id) ?? Array.Empty<PerfSession>());
        Assert.Equal(new[] { "God of War", "Apex Legends" }, list.Select(i => i.Name));
        Assert.Equal("4 h · 79 FPS", list[0].Line);
        Assert.Equal("8 h · sem medição", list[1].Line);
    }
}

public class BibliotecaAbasTests
{
    [Fact]
    public void BibliotecaTemQuatroAbasEAsFerramentasAbremDentroDela()
    {
        var nav = MBExtreme.UI.NavigationMap.Hubs;
        Assert.Equal(new[] { "Ajustes", "Modo Jogo", "Meus jogos", "Desempenho" }, nav["hub-games"].Select(t => t.Title));
        Assert.Equal(new[] { "hub-games" }, MBExtreme.UI.NavigationMap.HubPath("gamefps"));
        // as telas que se juntaram e as que abrem de dentro de Ajustes continuam acendendo a Biblioteca no menu
        foreach (string key in new[] { "gamelibrary", "bottleneck", "fps", "gameadvisor", "gamesettings", "latency" })
            Assert.Equal("hub-games", MBExtreme.UI.NavigationMap.SideKeyOf(key));
        Assert.All(MBExtreme.UI.NavigationMap.MovedTo.Values, to => Assert.NotNull(MBExtreme.UI.NavigationMap.SideKeyOf(to)));
        Assert.All(nav["hub-games"], t => Assert.InRange(MBExtreme.UI.NavigationMap.TabInfo[t.Key].Item2.Length, 3, 32));
        var pt = StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true);
        var tools = MBExtreme.UI.NavigationMap.GameTools.Select(t => t.Title).ToList();
        Assert.Equal(tools.OrderBy(t => t, pt), tools);
        // as telas continuam nos grupos de sempre do Painel
        Assert.Equal("test", MBExtreme.UI.NavigationMap.ModuleOf("gamefps")!.Key);
        Assert.Equal("opt", MBExtreme.UI.NavigationMap.ModuleOf("latency")!.Key);
    }
}

public class MenuEmGruposTests
{
    [Fact]
    public void PainelEAoVivoNoTopoECincoGruposComTitulo()
    {
        var side = MBExtreme.UI.NavigationMap.Sidebar;
        Assert.Equal(new[] { "home", "live" }, side[0].Items.Select(i => i.Key));
        Assert.Equal(new[] { "Criar conteúdo", "Internet e proteção", "Jogos", "Manutenção", "Meu PC", "Links", "Conta" },
            side.Where(s => s.Header.Length > 0).Select(s => s.Header));
        var keys = side.SelectMany(s => s.Items).Select(i => i.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(new[] { "support", "social", "hub-sobre" }, MBExtreme.UI.NavigationMap.RailLinks.Select(i => i.Key));
    }
}
