using MBExtreme.UI;
using Xunit;

namespace MBExtreme.Core.Tests;

public class DiscosMemoriaTelasTests
{
    [Fact]
    public void Discos_tem_4_abas_com_meus_discos_primeiro()
    {
        Assert.Equal(new[] { "disks", "tweaks-storage", "hub-disk-space", "diskmgr" }, NavigationMap.Hubs["hub-disks"].Select(t => t.Key));
        Assert.Equal(new[] { "largefiles", "diskmap" }, NavigationMap.Hubs["hub-disk-space"].Select(t => t.Key));
        Assert.Contains("hub-disk-space", NavigationMap.HubPath("diskmap"));
        // a antiga aba de saúde não aparece mais como aba separada
        Assert.DoesNotContain(NavigationMap.Hubs.Values.SelectMany(v => v), t => t.Key == "storage");
    }

    [Fact]
    public void Memoria_e_uma_tela_so_no_menu()
    {
        var side = NavigationMap.Sidebar.SelectMany(s => s.Items).Select(i => i.Key).ToList();
        Assert.Contains("memory", side);
        Assert.DoesNotContain(NavigationMap.Hubs.Values.SelectMany(v => v), t => t.Key == "ram-detail");
    }
}
