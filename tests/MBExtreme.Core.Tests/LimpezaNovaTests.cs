using MBExtreme.Core.Cleanup;
using Xunit;

namespace MBExtreme.Core.Tests;

/// <summary>Limpezas novas (Lixeira, WinSxS, drivers antigos...), selos, grupos e botões Marcar.</summary>
public class LimpezaNovaTests
{
    [Fact]
    public void CatalogoTemAsLimpezasNovasComSeloEGrupo()
    {
        var all = CleanupCatalog.Create().ToDictionary(c => c.Id);
        Assert.Equal(all.Count, CleanupCatalog.Create().Select(c => c.Id).Distinct().Count());
        foreach (var id in new[] { "recycle-bin", "delivery-optimization", "windows-logs", "component-store", "setup-temp", "icon-cache", "font-cache", "driver-installers", "old-drivers" })
            Assert.True(all.ContainsKey(id), id);
        Assert.All(all.Values, c => Assert.Contains(c.Group, CleanupGroups.All));
        // o que some de vez nunca vem marcado e sempre explica
        Assert.All(all.Values.Where(c => c.Permanent), c => { Assert.False(c.DefaultSelected); Assert.NotEmpty(c.Note); });
        Assert.All(all.Values.Where(c => c.Level == CleanupLevel.Advanced), c => Assert.False(c.DefaultSelected));
        Assert.Equal(TimeSpan.FromDays(7), all["windows-logs"].MinAge);
        Assert.Equal(SpecialCleanup.OldDrivers, all["old-drivers"].Special);
    }

    [Fact]
    public void GruposEmOrdemAlfabetica()
    {
        var pt = StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true);
        Assert.Equal(CleanupGroups.All.OrderBy(g => g, pt).ToList(), CleanupGroups.All);
    }

    [Fact]
    public void BotoesMarcar()
    {
        var safe = new CleanupItem(new CleanupCategory("a", "A", "d", Array.Empty<string>()), 10, 1);
        var moderate = new CleanupItem(new CleanupCategory("b", "B", "d", Array.Empty<string>(), DefaultSelected: false, Level: CleanupLevel.Moderate), 10, 1);
        var advancedUnknown = new CleanupItem(new CleanupCategory("c", "C", "d", Array.Empty<string>(), DefaultSelected: false, Level: CleanupLevel.Advanced), -1, 0);
        var empty = new CleanupItem(new CleanupCategory("e", "E", "d", Array.Empty<string>()), 0, 0);

        Assert.True(advancedUnknown.SizeUnknown);
        Assert.True(advancedUnknown.HasSomething);
        Assert.False(empty.HasSomething);
        Assert.True(CleanupSelection.Marked(safe, CleanupMark.Recommended));
        Assert.False(CleanupSelection.Marked(moderate, CleanupMark.Recommended));
        Assert.True(CleanupSelection.Marked(moderate, CleanupMark.SafeAndModerate));
        Assert.False(CleanupSelection.Marked(advancedUnknown, CleanupMark.SafeAndModerate));
        Assert.True(CleanupSelection.Marked(advancedUnknown, CleanupMark.AdvancedOnly));
        Assert.False(CleanupSelection.Marked(empty, CleanupMark.All));
        Assert.False(CleanupSelection.Marked(safe, CleanupMark.None));
    }

    [Fact]
    public void DriversAntigosFicaSoAVersaoMaisNova()
    {
        const string csv = """"
            "Driver","OriginalFileName","ProviderName","ClassName","Version"
            "oem3.inf","C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64_a\nv_dispi.inf","NVIDIA","Display","31.0.15.3623"
            "oem9.inf","C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64_b\nv_dispi.inf","NVIDIA","Display","32.0.15.6094"
            "oem5.inf","C:\Windows\System32\DriverStore\FileRepository\nv_dispi.inf_amd64_c\nv_dispi.inf","NVIDIA","Display","30.0.14.7141"
            "oem4.inf","C:\Windows\System32\DriverStore\FileRepository\rt640x64.inf_amd64_d\rt640x64.inf","Realtek","Net","10.68.815.2023"
            "oem7.inf","C:\Windows\System32\DriverStore\FileRepository\rtkaud.inf_amd64_e\rtkaud.inf","Realtek ""Audio""","MEDIA","6.0.9600.1"
            "netrtwlane.inf","C:\Windows\System32\DriverStore\FileRepository\netrtwlane.inf_amd64_f\netrtwlane.inf","Microsoft","Net","1.0.0.0"
            """";
        var all = OldDrivers.Parse(csv, folder => folder.EndsWith("_a") ? 700 : 100);
        Assert.Equal(5, all.Count);   // o driver da caixa do Windows (sem "oem") fica de fora
        Assert.Equal("Realtek \"Audio\"", all.Single(d => d.PublishedName == "oem7.inf").Provider);
        var old = OldDrivers.Pick(all);
        Assert.Equal(new[] { "oem3.inf", "oem5.inf" }, old.Select(d => d.PublishedName).OrderBy(x => x).ToArray());
        Assert.Equal(800, old.Sum(d => d.Bytes));
    }

    [Fact]
    public void PastasDeSobrasDeDriver()
    {
        var folders = CleanupCatalog.DriverInstallerFolders();
        Assert.Equal(3, folders.Count);
        Assert.Contains(folders, f => f.EndsWith("NVIDIA"));
    }
}
