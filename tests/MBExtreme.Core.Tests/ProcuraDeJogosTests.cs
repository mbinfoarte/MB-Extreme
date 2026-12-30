using MBExtreme.Core.Games;
using Xunit;

namespace MBExtreme.Core.Tests;

public class ProcuraDeJogosTests
{
    private static InstalledGame Jogo(string id, string nome, string pasta, string? exe = null, GameLauncher loja = GameLauncher.Pc, string? abre = null) => new(id, nome, loja, pasta, exe, abre);

    [Theory]
    [InlineData("EA SPORTS FC™ 27", "Electronic Arts", "FC27.exe", false, GameVerdict.Jogo)]
    [InlineData("Jogo Novo", "Electronic Arts", "novo.exe", false, GameVerdict.Jogo)]
    [InlineData("UFL", "", "UFL.exe", true, GameVerdict.Jogo)]
    [InlineData("Jogo sem loja", "", "x.exe", false, GameVerdict.Nao)]
    [InlineData("Football Manager 2026", "", "fm.exe", true, GameVerdict.Jogo)]
    [InlineData("EA app", "Electronic Arts", "EADesktop.exe", true, GameVerdict.Nao)]
    [InlineData("Ubisoft Connect", "Ubisoft", "upc.exe", true, GameVerdict.Nao)]
    [InlineData("Riot Vanguard", "Riot Games, Inc.", "vgtray.exe", false, GameVerdict.Nao)]
    [InlineData("Wallpaper Engine", "", "wallpaper64.exe", true, GameVerdict.Nao)]
    [InlineData("Roblox Player for Maria", "Roblox Corporation", "RobloxPlayerBeta.exe", false, GameVerdict.Jogo)]
    [InlineData("Roblox Studio for Maria", "Roblox Corporation", "RobloxStudioBeta.exe", false, GameVerdict.Nao)]
    [InlineData("Minecraft Launcher", "Mojang", "MinecraftLauncher.exe", false, GameVerdict.Jogo)]
    [InlineData("Google Chrome", "Google LLC", "chrome.exe", false, GameVerdict.Nao)]
    public void SeparaJogoDeLojaEPrograma(string nome, string editora, string exe, bool arquivos, GameVerdict esperado) =>
        Assert.Equal(esperado, GameDiscovery.Classify(nome, editora, exe, arquivos));

    [Fact]
    public void ProgramaMarcadoPeloWindowsSemOutraPistaViraDuvida() =>
        Assert.Equal(GameVerdict.Duvida, GameDiscovery.Classify("RetroArch", null, "retroarch.exe", gameFiles: false, windowsSaysGame: true));

    [Theory]
    [InlineData("UnityPlayer.dll", true)]
    [InlineData("UFL/Binaries/Win64/UFL-Win64-Shipping.exe", true)]
    [InlineData("__Installer\\installerdata.xml", true)]
    [InlineData("EasyAntiCheat", true)]
    [InlineData("bin\\steam_api64.dll", true)]
    [InlineData("resources\\app.asar", false)]
    [InlineData("chrome.exe", false)]
    public void ReconheceArquivosQueSoJogosTem(string arquivo, bool jogo) => Assert.Equal(jogo, GameDiscovery.HasGameFiles(new[] { arquivo }));

    [Fact]
    public void CodigoDaEditoraIgualAoDoWindows() =>
        Assert.Equal("8wekyb3d8bbwe", GameDiscovery.PublisherId("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"));

    [Fact]
    public void LeOJogoDoGamePass()
    {
        var info = GameDiscovery.ParseXboxConfig("""
            <?xml version="1.0" encoding="utf-8"?>
            <Game configVersion="1"><Identity Name="Microsoft.624F8B84B80" Publisher="CN=Microsoft Corporation" Version="1.0.0.0"/>
            <ExecutableList><Executable Name="bin\ForzaHorizon5.exe" Id="Forza"/></ExecutableList>
            <ShellVisuals DefaultDisplayName="Forza Horizon 5"/></Game>
            """);
        Assert.NotNull(info);
        Assert.Equal("Forza Horizon 5", info!.DisplayName);
        Assert.Equal("ForzaHorizon5.exe", info.ExeName);
        Assert.Equal(@"shell:AppsFolder\Microsoft.624F8B84B80_abc!Forza", GameDiscovery.AppsFolderTarget(info.IdentityName, "abc", info.AppId));
        Assert.Null(GameDiscovery.ParseXboxConfig("lixo"));
        Assert.Null(GameDiscovery.ParseXboxConfig("<!DOCTYPE x [<!ENTITY a SYSTEM \"file:///c:/x\">]><Game/>"));
    }

    [Fact]
    public void JogoDaLojaDoWindowsUsaARedeDoXbox()
    {
        var jogo = GameDiscovery.ParseAppxManifest("""
            <Package xmlns="a" xmlns:uap="b"><Applications><Application Id="App" Executable="Solitaire.exe"><Extensions>
            <uap:Extension Category="windows.protocol"><uap:Protocol Name="ms-xbl-34f1d6d5"/></uap:Extension></Extensions></Application></Applications></Package>
            """);
        Assert.True(jogo.XboxLive);
        Assert.Equal(("App", "Solitaire.exe"), (jogo.AppId, jogo.ExeName));
        Assert.False(GameDiscovery.ParseAppxManifest("<Package><Applications><Application Id=\"Calc\"/></Applications></Package>").XboxLive);
        Assert.Equal("Microsoft Solitaire Collection", GameDiscovery.NameFromPackage("Microsoft.MicrosoftSolitaireCollection"));
        Assert.True(GameDiscovery.IsStoreGame("king.com.CandyCrushSaga"));
        Assert.False(GameDiscovery.IsStoreGame("Microsoft.WindowsCalculator"));
    }

    [Fact]
    public void LeAPastaDeJogosDoXbox()
    {
        byte[] data = "RGBX"u8.ToArray().Concat(new byte[] { 1, 0, 0, 0 }).Concat(System.Text.Encoding.Unicode.GetBytes("Meus Jogos\0")).ToArray();
        Assert.Equal("Meus Jogos", GameDiscovery.ParseGamingRoot(data));
        Assert.Null(GameDiscovery.ParseGamingRoot(new byte[] { 1, 2, 3 }));
        Assert.Null(GameDiscovery.ParseGamingRoot("RGBX"u8.ToArray().Concat(new byte[] { 1, 0, 0, 0 }).Concat(System.Text.Encoding.Unicode.GetBytes("..\\x")).ToArray()));
    }

    [Fact]
    public void LeOJogoDaEa()
    {
        const string xml = """
            <DiPManifest><gameTitles><gameTitle locale="en_US">EA SPORTS FC™ 27</gameTitle></gameTitles><runtime>
            <launcher uid="1"><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\EA Sports\FC 27\Install Dir]FC27_Trial.exe</filePath><trial>1</trial></launcher>
            <launcher uid="2"><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\EA Sports\FC 27\Install Dir]EAAntiCheat.GameServiceLauncher.exe</filePath><trial>0</trial></launcher>
            </runtime></DiPManifest>
            """;
        Assert.Equal(new EaGameInfo("EA SPORTS FC 27", "EAAntiCheat.GameServiceLauncher.exe"), GameDiscovery.ParseEaInstaller(xml));
        Assert.Null(GameDiscovery.ParseEaInstaller(xml.Replace("EAAntiCheat.GameServiceLauncher.exe", @"..\..\outro.exe"))!.LauncherFile);
    }

    [Fact]
    public void LeOsJogosDaRiot()
    {
        Assert.Equal(@"C:\Riot Games\VALORANT\live", GameDiscovery.ParseRiotPath("locale: \"pt_BR\"\nproduct_install_full_path: \"C:/Riot Games/VALORANT/live\"\n"));
        Assert.Equal(("valorant", "live", "VALORANT"), GameDiscovery.RiotProduct("valorant.live"));
        Assert.Null(GameDiscovery.RiotProduct("Riot Client."));
        Assert.Null(GameDiscovery.RiotProduct("valorant.live --x"));
        Assert.Equal(@"C:\Riot Games\Riot Client\RiotClientServices.exe", GameDiscovery.ParseRiotClient("{\"rc_default\":\"C:/Riot Games/Riot Client/RiotClientServices.exe\"}"));
    }

    [Fact]
    public void MesmoJogoEmDuasFontesApareceUmaVez()
    {
        var lista = GameDiscovery.Merge(new[]
        {
            new GameCandidate(Jogo("steam:730", "Counter-Strike 2", @"D:\Steam\steamapps\common\CS2", null, GameLauncher.Steam), true),
            new GameCandidate(Jogo("pc:a", "cs2", @"D:\Steam\steamapps\common\CS2\game", "cs2.exe"), false),
            new GameCandidate(Jogo("pc:b", "UFL", @"E:\Jogos\UFL", "ufl.exe"), false),
            new GameCandidate(Jogo("pc:c", "UFL 2", @"E:\Jogos\UFL 2", "ufl2.exe"), true),
        }, Array.Empty<InstalledGame>());
        Assert.Equal(new[] { "steam:730", "pc:b", "pc:c" }, lista.Select(l => l.Game.Id));
        Assert.Equal("cs2.exe", lista[0].Game.ExeName);
    }

    [Fact]
    public void JogoAdicionadoAMaoGanhaALojaSemPerderOsDados()
    {
        string exe = @"D:\EA Games\FC 27\FC27.exe";
        var manual = Jogo(GameLibraryStore.ManualId(exe), "FC27", @"D:\EA Games\FC 27", "FC27.exe", GameLauncher.Manual, exe);
        var lista = GameDiscovery.Merge(new[] { new GameCandidate(Jogo("pc:fc", "EA SPORTS FC 27", @"D:\EA Games\FC 27", "FC27.exe", GameLauncher.Ea, @"D:\EA Games\FC 27\x.exe"), true) }, new[] { manual });
        var unico = Assert.Single(lista).Game;
        Assert.Equal((manual.Id, "EA SPORTS FC 27", GameLauncher.Ea), (unico.Id, unico.Name, unico.Launcher));
    }

    [Theory]
    [InlineData("Electronic Arts", @"D:\X\FC", GameLauncher.Ea)]
    [InlineData("", @"C:\Program Files\Epic Games\Alan", GameLauncher.Epic)]
    [InlineData("Blizzard Entertainment", @"D:\Overwatch", GameLauncher.BattleNet)]
    [InlineData("", @"D:\Jogos\UFL", GameLauncher.Pc)]
    public void DescobreALoja(string editora, string pasta, GameLauncher loja) => Assert.Equal(loja, GameDiscovery.LauncherOf(editora, pasta));

    [Fact]
    public void ExecutavelConhecidoVenceOTamanho() =>
        Assert.Equal("FC27.exe", ExeGuesser.Pick(new[] { ("FC27.exe", 10L), ("Ferramenta.exe", 900L), ("EAAntiCheat.GameServiceLauncher.exe", 999L) }));

    [Fact]
    public void PerguntaUmaVezSoELembraAResposta()
    {
        string arquivo = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "games.json");
        try
        {
            var store = new GameLibraryStore(arquivo);
            var achados = new[]
            {
                new GameCandidate(Jogo("a", "Alan Wake", "A"), true), new GameCandidate(Jogo("b", "RetroArch", "B"), false), new GameCandidate(Jogo("c", "Outro", "C"), false),
            };
            Assert.Equal(new[] { "a" }, store.SaveScan(achados, DateTime.Now).Select(g => g.Id));
            Assert.Equal(new[] { "c", "b" }, store.Doubts().Select(g => g.Id));
            store.Answer("b", true);
            store.Answer("c", false);
            Assert.Empty(store.Doubts());
            Assert.Equal(new[] { "a", "b" }, store.Found().Select(g => g.Id));

            var outra = new GameLibraryStore(arquivo);
            Assert.Empty(outra.SaveScan(achados, DateTime.Now));   // nada de novo
            Assert.Empty(outra.Doubts());
            Assert.Equal(new[] { "a", "b" }, outra.Found().Select(g => g.Id));
            var novo = outra.SaveScan(achados.Append(new GameCandidate(Jogo("d", "UFL", "D"), true)).ToArray(), DateTime.Now);
            Assert.Equal("UFL", Assert.Single(novo).Name);
        }
        finally { Directory.Delete(Path.GetDirectoryName(arquivo)!, true); }
    }

    [Fact]
    public void CapaAutomaticaSoAceitaOJogoCerto()
    {
        var steam = new[] { new CoverCandidate("1", "Forza Horizon 5 Premium", "u"), new CoverCandidate("2", "Forza Horizon 5™", "u") };
        Assert.Equal("2", CoverAuto.PickSteam("Forza Horizon 5", steam)!.AppId);
        Assert.Null(CoverAuto.PickSteam("UFL", steam));

        CoverCandidate Web(string titulo, int w, int h) => new(WebCoverSearch.WebAppId, titulo, "https://x.com/a.jpg", "https://x.com/a.jpg", w, h);
        var web = new[] { Web("UFL gameplay", 1920, 1080), Web("Outra capa", 600, 900), Web("UFL capa oficial", 600, 900) };
        Assert.Equal("UFL capa oficial", CoverAuto.PickWeb("UFL", web)!.Name);
        Assert.Null(CoverAuto.PickWeb("Jogo Inexistente", web));
    }
}

public class PreparoAutomaticoTests
{
    [Fact]
    public void PlanoDeTodoJogoTemEnergiaENaoPedeReinicio()
    {
        var catalogo = MBExtreme.Core.Tweaks.TweakCatalog.Create(new MBExtreme.Core.Tweaks.TweakStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json")));
        foreach (var perfil in GameProfiles.All)
        {
            var ids = GameAutoPlan.Tweaks(perfil, catalogo);
            Assert.Equal("perf-power-ultimate", ids[0]);
            Assert.All(ids, id =>
            {
                var t = catalogo.Single(x => x.Id == id);
                Assert.False(t.RequiresRestart);
                Assert.Equal(MBExtreme.Core.Tweaks.TweakRisk.Low, t.Risk);
            });
            Assert.DoesNotContain("periph-mouse-accel", ids);
        }
        Assert.True(GameAutoPlan.IsEnergy("power-min-cpu") && GameAutoPlan.IsEnergy("perf-power-ultimate"));
        Assert.False(GameAutoPlan.IsEnergy("game-mmcss"));
    }

    [Fact]
    public void NaoRepeteNemMexeNoQueFoiDesfeito()
    {
        var jogo = new InstalledGame("a", "UFL", GameLauncher.Pc, "", "ufl.exe", null);
        var s = new GameSettings();
        Assert.True(GameAutoPlan.Needs(jogo, s, null));
        Assert.False(GameAutoPlan.Needs(jogo with { ExeName = null }, s, null));
        s.AutoProfile = true; s.OptimizedAt = DateTime.Now; s.ProfileOffered = GameAutoPlan.Version(null);
        Assert.False(GameAutoPlan.Needs(jogo, s, null));
        Assert.True(GameAutoPlan.Ready(s));
        Assert.True(GameAutoPlan.Needs(jogo, s, GameTitles.Find("Fortnite", null)));   // chegou um Perfil MB para ele
        Assert.False(GameAutoPlan.Needs(jogo, new GameSettings { NoAuto = true }, null));
    }

    [Theory]
    [InlineData("FC27", true)]
    [InlineData("launcher", false)]
    [InlineData("javaw", false)]
    public void NaoVigiaNomeGenerico(string nome, bool vigia) => Assert.Equal(vigia, GameAutoPlan.CanWatch(nome));
}
