using MBExtreme.Core.Gamepads;
using Xunit;

namespace MBExtreme.Core.Tests;

public class OverclockConferenciaTests
{
    [Fact]
    public void Sem_driver_o_proximo_passo_e_instalar()
    {
        var c = OverclockDiagnosis.Run(usb: true, driverInstalled: false, serviceRunning: false, filterOnPad: false, memoryIntegrityOn: false, measuredHz: 250);
        Assert.Contains("Instalar driver", OverclockDiagnosis.NextStep(c)!.Next);
    }

    [Fact]
    public void Driver_parado_com_integridade_de_memoria_explica_o_bloqueio()
    {
        var c = OverclockDiagnosis.Run(true, true, false, false, memoryIntegrityOn: true, measuredHz: 250);
        Assert.Contains("Integridade de memória", OverclockDiagnosis.NextStep(c)!.Next);
    }

    [Fact]
    public void Sem_filtro_no_controle_mostra_os_cliques_da_janela()
    {
        var c = OverclockDiagnosis.Run(true, true, true, filterOnPad: false, memoryIntegrityOn: false, measuredHz: 250);
        var next = OverclockDiagnosis.NextStep(c)!.Next!;
        Assert.Contains("Filter On Device", next);
        Assert.Contains("Mice Only", next);
    }

    [Fact]
    public void Tudo_certo_a_1000_Hz()
    {
        var c = OverclockDiagnosis.Run(true, true, true, true, false, 998);
        Assert.Null(OverclockDiagnosis.NextStep(c));
        Assert.Contains("ativo", c[^1].Text);
    }

    [Fact]
    public void Fora_do_cabo_e_o_primeiro_aviso() =>
        Assert.Contains("cabo", OverclockDiagnosis.NextStep(OverclockDiagnosis.Run(false, false, false, false, false, null))!.Next);

    [Fact]
    public void Acha_a_pasta_do_driver_sem_patch()
    {
        var folders = new[] { @"C:\t\hidusbf\DRIVER\AMD64", @"C:\t\hidusbf\DRIVER\AMD64_AS\NOPATCH", @"C:\t\hidusbf\DRIVER\AMD64\NOPATCH" };
        Assert.EndsWith("AMD64_AS/NOPATCH", OverclockDiagnosis.NoPatchFolder(folders));
        Assert.Null(OverclockDiagnosis.NoPatchFolder(new[] { @"C:\t\DRIVER\AMD64" }));
    }

    [Fact]
    public void Versao_sem_patch_vai_para_a_pasta_que_o_Setup_instala()
    {
        // pacote real: DRIVER\AMD64_AS\NoPatch\hidusbf.sys substitui DRIVER\AMD64_AS\hidusbf.sys (como o nopatch.cmd do autor)
        var files = new[]
        {
            @"C:\t\DRIVER\AMD64_AS\hidusbf.sys",
            @"C:\t\DRIVER\AMD64_AS\NoPatch\hidusbf.sys",
            @"C:\t\DRIVER\AMD64_AS\1khz\hidusbf.sys",
            @"C:\t\DRIVER\AMD64\nopatch\hidusbf.sys",
            @"C:\t\DRIVER\98ME\hidusbf.sys",
        };
        var copies = OverclockDiagnosis.NoPatchCopies(files);
        Assert.Equal(2, copies.Count);
        Assert.Contains((@"C:\t\DRIVER\AMD64_AS\NoPatch\hidusbf.sys", @"C:\t\DRIVER\AMD64_AS\hidusbf.sys"), copies);
        Assert.Contains((@"C:\t\DRIVER\AMD64\nopatch\hidusbf.sys", @"C:\t\DRIVER\AMD64\hidusbf.sys"), copies);
        Assert.Empty(OverclockDiagnosis.NoPatchCopies(new[] { @"C:\t\DRIVER\AMD64_AS\hidusbf.sys" }));
    }

    [Fact]
    public void Filtro_sem_driver_rodando_avisa_controle_apagado()
    {
        var c = OverclockDiagnosis.Run(true, driverInstalled: true, serviceRunning: false, filterOnPad: true, memoryIntegrityOn: true, measuredHz: null);
        var next = OverclockDiagnosis.NextStep(c)!;
        Assert.Contains("apagado", next.Text);
        Assert.Contains("Consertar", next.Next);
    }
}
