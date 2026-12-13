using System.Globalization;
using MBExtreme.Core.Diagnostics;
using MBExtreme.Core.Drivers;
using MBExtreme.Core.Operations;
using Xunit;

namespace MBExtreme.Core.Tests;

public class DriversRodaTests
{
    private static readonly DateTime Now = new(2026, 12, 7);

    private static InstalledDriver Inst(string device, string cls) => new(device, cls, "Fab", "1.0", Now.AddYears(-1), true, "oem1.inf");

    private static PendingDriver Wu(string id, string title, string model = "", string hw = "") =>
        new(id, title, "Fab", model, "2026-11-01", hw);

    private static string G(int n) => $"{n:00000000}-0000-0000-0000-000000000000";

    [Fact]
    public void Tipos_em_ordem_alfabetica_com_Outros_no_fim()
    {
        var titles = DriverScan.Categories.Select(c => c.Title).ToList();
        Assert.Equal("Outros", titles[^1]);
        var head = titles.Take(titles.Count - 1).ToList();
        Assert.Equal(head.OrderBy(t => t, StringComparer.Create(new CultureInfo("pt-BR"), CompareOptions.IgnoreCase)), head);
        Assert.Contains("BIOS", titles);
        Assert.Equal(titles.Count, DriverScan.Categories.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void Tipo_pelo_nome()
    {
        Assert.Equal("video", DriverScan.CategoryIdOf("Display NVIDIA GeForce RTX 4060"));
        Assert.Equal("wifi", DriverScan.CategoryIdOf("Intel(R) Wi-Fi 6 AX201"));
        Assert.Equal("rede", DriverScan.CategoryIdOf("Net Realtek PCIe GbE Family Controller"));
        Assert.Equal("audio", DriverScan.CategoryIdOf("MEDIA Realtek High Definition Audio"));
        Assert.Equal("outros", DriverScan.CategoryIdOf("Impressora HP"));
    }

    [Fact]
    public void Aparelho_sem_driver_casa_com_o_Windows_Update_pelo_ID()
    {
        var problems = new[]
        {
            new ProblemDevice("Controlador Ethernet", "Net", 28, "PCI\\X\\1", new[] { "PCI\\VEN_10EC&DEV_8168&REV_15" }),
            new ProblemDevice("Aparelho desconhecido", "", 28, "ACPI\\Y\\2", new[] { "ACPI\\ABC0001" }),
        };
        var pending = new[] { Wu(G(1), "Realtek - Net - 10.1", "Realtek PCIe GbE", "PCI\\VEN_10EC&DEV_8168") };
        var r = DriverScan.Build(new[] { Inst("Wi-Fi AX201", "Net") }, problems, pending, Array.Empty<GpuDriverInfo>(), null, null, Now);

        var eth = r.Items.Single(i => i.Device == "Controlador Ethernet");
        Assert.Equal(DriverItemKind.Missing, eth.Kind);
        Assert.Equal(DriverSource.WindowsUpdate, eth.Source);
        Assert.Equal(new[] { G(1) }, eth.UpdateIds);
        Assert.Equal("rede", eth.CategoryId);

        var unknown = r.Items.Single(i => i.Device == "Aparelho desconhecido");
        Assert.False(unknown.CanInstall);
        Assert.Contains("catalog.update.microsoft.com", unknown.Page);

        Assert.DoesNotContain(r.Items, i => i.Key == "wu:" + G(1));   // o mesmo driver não aparece duas vezes
        var rede = r.Categories.Single(c => c.Category.Id == "rede");
        Assert.Equal(WheelState.Bad, rede.State);
        Assert.Equal("1 sem driver", rede.Status);
    }

    [Fact]
    public void Nvidia_mais_nova_substitui_o_video_do_Windows_Update()
    {
        var gpu = new GpuDriverInfo("NVIDIA GeForce RTX 4060", GpuVendor.Nvidia, "32.0.15.6094", "560.94", Now.AddMonths(-3));
        var pending = new[] { Wu(G(2), "NVIDIA - Display - 31.0.15.5222", "NVIDIA GeForce RTX 4060"), Wu(G(3), "Intel - System - 1.0", "Intel Chipset") };
        var r = DriverScan.Build(new[] { Inst("NVIDIA GeForce RTX 4060", "Display") }, Array.Empty<ProblemDevice>(), pending, new[] { gpu },
            new NvidiaLatest("566.36", "https://us.download.nvidia.com/x.exe"), null, Now);

        var video = r.Items.Where(i => i.CategoryId == "video").ToList();
        Assert.Single(video);
        Assert.Equal(DriverSource.Nvidia, video[0].Source);
        Assert.Equal("560.94", video[0].Current);
        Assert.Equal("566.36", video[0].New);
        Assert.Contains(r.Items, i => i.Key == "wu:" + G(3));
        Assert.Equal("1 atualização", r.Categories.Single(c => c.Category.Id == "video").Status);

        // NVIDIA já em dia: nenhuma linha da NVIDIA, e o do Windows Update continua
        var same = DriverScan.Build(Array.Empty<InstalledDriver>(), Array.Empty<ProblemDevice>(), pending, new[] { gpu }, new NvidiaLatest("560.94", "u"), null, Now);
        Assert.DoesNotContain(same.Items, i => i.Source == DriverSource.Nvidia);
        Assert.Contains(same.Items, i => i.Key == "wu:" + G(2));
    }

    [Fact]
    public void Situacao_de_cada_tipo()
    {
        var installed = new[] { Inst("Realtek Audio", "MEDIA"), Inst("USB Root Hub", "USB") };
        var r = DriverScan.Build(installed, Array.Empty<ProblemDevice>(), Array.Empty<PendingDriver>(), Array.Empty<GpuDriverInfo>(), null, null, Now);
        Assert.Equal(("Tudo certo", WheelState.Ok), Pick(r, "audio"));
        Assert.Equal(("Nenhum aparelho", WheelState.Unverified), Pick(r, "bluetooth"));
        Assert.Equal(("Não identificada", WheelState.Unverified), Pick(r, "bios"));
        Assert.Equal("Todos os drivers estão em dia.", DriverScan.Summary(r));

        var noWu = DriverScan.Build(installed, Array.Empty<ProblemDevice>(), null, Array.Empty<GpuDriverInfo>(), null, null, Now);
        Assert.Equal(("Sem consulta ao Windows Update", WheelState.Unverified), Pick(noWu, "audio"));
        Assert.False(noWu.UpdatesChecked);
        Assert.Contains("Não deu para consultar", DriverScan.Summary(noWu));
    }

    private static (string, WheelState) Pick(DriverScanResult r, string id)
    {
        var c = r.Categories.Single(x => x.Category.Id == id);
        return (c.Status, c.State);
    }

    [Fact]
    public void BIOS_so_informa()
    {
        var board = new Motherboard("ASUSTeK COMPUTER INC.", "PRIME B550M-A", "3002", new DateTime(2023, 3, 10));
        var r = DriverScan.Build(Array.Empty<InstalledDriver>(), Array.Empty<ProblemDevice>(), Array.Empty<PendingDriver>(), Array.Empty<GpuDriverInfo>(), null, board, Now);
        var bios = r.Categories.Single(c => c.Category.Id == "bios");
        Assert.Equal("De 2023 (3 anos)", bios.Status);
        Assert.Equal(WheelState.Ok, bios.State);
        Assert.Empty(bios.Items);   // o MB não atualiza BIOS sozinho
        Assert.Contains("asus.com", bios.Page);
        Assert.Equal("menos de 1 ano", DriverScan.Age(Now.AddMonths(-5), Now));
        Assert.Equal("1 ano", DriverScan.Age(Now.AddMonths(-13), Now));
    }

    [Fact]
    public void Plano_de_instalacao_na_ordem_da_roda_sem_os_manuais()
    {
        var items = new[]
        {
            new DriverItem("a", "wifi", "Wi-Fi", "", "x", "", DriverItemKind.Update, DriverSource.WindowsUpdate, new[] { G(4) }, null, ""),
            new DriverItem("b", "audio", "Áudio", "", "x", "", DriverItemKind.Update, DriverSource.WindowsUpdate, new[] { G(5) }, null, ""),
            new DriverItem("c", "outros", "Desconhecido", "Sem driver", "", "", DriverItemKind.Missing, DriverSource.None, Array.Empty<string>(), "https://x", ""),
        };
        var plan = DriverScan.InstallPlan(items);
        Assert.Equal(new[] { "audio", "wifi" }, plan.Select(p => p.Category.Id));
        Assert.Contains("1 precisa(m) do site", DriverScan.Summary(new DriverScanResult(Array.Empty<CategorySummary>(), items, null, true)));
    }

    [Fact]
    public void Drivers_aparecem_na_Central_Desfazer_com_o_caminho_de_volta()
    {
        Assert.Contains("Restauração do Sistema", UndoCenter.IrreversibleNote(OperationKind.Driver));
        Assert.True(DriverScan.CompareVersions("566.36", "560.94") > 0);
        Assert.Equal("PCI\\VEN_1&DEV_2", DriverScan.NormalizeHardwareId(" pci\\ven_1&dev_2&rev_03 "));
    }
}
