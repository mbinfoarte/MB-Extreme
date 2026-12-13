using Xunit;
using MBExtreme.Core.Tweaks;

namespace MBExtreme.Core.Tests;

/// <summary>Ajustes novos do Windows (aparência, barra, Explorador, privacidade, segurança...) e as áreas da tela.</summary>
public class AjustesDoWindowsTests
{
    private static IReadOnlyList<Tweak> Catalog() =>
        TweakCatalog.Create(new TweakStore(Path.Combine(Path.GetTempPath(), $"mbx-win-{Guid.NewGuid():N}.json")));

    [Fact]
    public void NovosAjustesEntramNoCatalogoSemRepetir()
    {
        var all = Catalog();
        var ids = all.Select(t => t.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        foreach (var id in new[]
        {
            "win-admin-shares", "win-advertising-id", "win-autoplay-off", "win-click-to-do", "win-clipboard-cloud", "win-clipboard-history",
            "win-clock-seconds", "win-dark-mode", "win-desktop-thispc", "win-numlock", "win-onedrive-off", "win-online-speech",
            "win-perm-account", "win-perm-contacts", "win-perm-location", "win-remote-assistance", "win-scoobe", "win-search-cloud",
            "win-search-highlights", "win-separate-process", "win-show-hidden", "win-silent-apps", "win-smb1-off", "win-start-bing",
            "win-store-openwith", "win-svc-remote-registry", "win-taskbar-left", "win-taskview-hide", "win-wu-no-reboot",
        })
            Assert.Contains(id, ids);
    }

    [Fact]
    public void AjusteModeradoOuAvancadoTemAvisoENaoERecomendado()
    {
        foreach (var t in Catalog().Where(t => t.Id.StartsWith("win-") && t.Risk != TweakRisk.Low))
        {
            Assert.False(t.Recommended, t.Id);
            Assert.False(string.IsNullOrWhiteSpace(t.Warning), t.Id);
        }
    }

    [Fact]
    public void AreaDoAjuste()
    {
        var all = Catalog().ToDictionary(t => t.Id);
        Assert.Equal(TweakArea.Security, TweakAreas.Of(all["win-smb1-off"]));
        Assert.Equal(TweakArea.Services, TweakAreas.Of(all["win-svc-remote-registry"]));
        Assert.Equal(TweakArea.Services, TweakAreas.Of(all["perf-svc-sysmain"]));
        Assert.Equal(TweakArea.Ai, TweakAreas.Of(all["priv-copilot"]));
        Assert.Equal(TweakArea.Explorer, TweakAreas.Of(all["qol-show-extensions"]));
        Assert.Equal(TweakArea.Taskbar, TweakAreas.Of(all["proc-endtask-taskbar"]));
        Assert.Equal(TweakArea.Energy, TweakAreas.Of(all["power-usb-suspend"]));
        Assert.Equal(TweakArea.Input, TweakAreas.Of(all["periph-mouse-accel"]));
    }

    [Fact]
    public void AreasEmOrdemAlfabetica()
    {
        var titles = TweakAreas.All.Select(a => a.Title).ToList();
        Assert.Equal(titles.OrderBy(t => t, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true)).ToList(), titles);
        Assert.Equal(Enum.GetValues<TweakArea>().Length, titles.Count);
    }

    [Fact]
    public void AvisoDepoisDeAplicar()
    {
        var all = Catalog().ToDictionary(t => t.Id);
        Assert.Equal(AfterApply.Explorer, all["win-taskbar-left"].After);
        Assert.Equal(AfterApply.Restart, all["win-smb1-off"].After);
        Assert.True(all["win-smb1-off"].RequiresRestart);
        Assert.Equal("reinicia o Explorer", TweakAreas.AfterText(AfterApply.Explorer));
        Assert.Equal("", TweakAreas.AfterText(AfterApply.None));
        Assert.Equal("Moderado", TweakAreas.RiskSeal(TweakRisk.Medium));
    }

    [Fact]
    public void AjusteDeWindows11SoApareceNoWindows11()
    {
        var all = Catalog().ToDictionary(t => t.Id);
        var old = Tweak.WindowsBuild;
        try
        {
            Tweak.WindowsBuild = () => 19045;
            Assert.False(all["win-taskbar-left"].IsCompatible);
            Assert.True(all["win-taskview-hide"].IsCompatible);
            Tweak.WindowsBuild = () => 26100;
            Assert.True(all["win-click-to-do"].IsCompatible);
        }
        finally { Tweak.WindowsBuild = old; }
    }
}
