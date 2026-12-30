using MBExtreme.Core.Gamepads;
using MBExtreme.Core.Hardware;
using MBExtreme.Core.Licensing;
using MBExtreme.UI;
using Xunit;

namespace MBExtreme.Core.Tests;

public class ControleTelasNovasTests
{
    private const PerfTarget Everything = PerfTarget.Pad | PerfTarget.Mouse | PerfTarget.Keyboard | PerfTarget.Gpu | PerfTarget.Usb;

    [Fact]
    public void Controle_tem_cinco_abas_e_tres_telas_recuadas_no_menu()
    {
        Assert.Equal(new[] { "Meu controle", "Emulação", "Calibrador", "Luz", "Ajustes finos" }, NavigationMap.Hubs["hub-control"].Select(t => t.Title));
        Assert.Equal(new[] { "Desempenho e latência", "Mira do mouse", "Teclado e mouse" }, NavigationMap.PadSections.Select(s => s.Title));
        Assert.All(NavigationMap.PadSections, s =>
        {
            Assert.Equal("hub-control", NavigationMap.SideKeyOf(s.Key));
            Assert.Equal(s.Key, NavigationMap.PadSectionOf(s.Key));
            Assert.Empty(NavigationMap.HubPath(s.Key));   // abre sozinha, sem as abas do Controle
        });
    }

    [Theory]
    [InlineData("pad-analyzer", "mbc-perf")]
    [InlineData("pad-overclock", "mbc-perf")]
    [InlineData("pad-profiles", null)]
    [InlineData("mbc-emu", null)]
    public void Ferramentas_do_controle_continuam_acendendo_o_menu(string key, string? section)
    {
        Assert.Equal("hub-control", NavigationMap.SideKeyOf(key));
        Assert.Equal(section, NavigationMap.PadSectionOf(key));
    }

    [Theory]
    [InlineData("usb-ports")]
    [InlineData("pad-competitive")]
    public void Telas_que_sairam_levam_para_desempenho_e_latencia(string old)
    {
        Assert.Equal("mbc-perf", NavigationMap.MovedTo[old]);
        Assert.Equal("hub-control", NavigationMap.SideKeyOf(old));
    }

    [Fact]
    public void Cada_aparelho_leva_so_os_ajustes_dele()
    {
        Assert.Empty(PerfPlan.TweakIds(PerfTarget.None, CompetitiveLevel.Extreme));
        var mouse = PerfPlan.TweakIds(PerfTarget.Mouse, CompetitiveLevel.Basico);
        Assert.Contains(PerfPlan.MousePower, mouse);
        Assert.DoesNotContain(PerfPlan.KeyboardPower, mouse);
        Assert.DoesNotContain(PadCompetitive.BluetoothPower, mouse);
        var gpu = PerfPlan.TweakIds(PerfTarget.Gpu, CompetitiveLevel.Extreme);
        Assert.Contains("game-msi-mode", gpu);
        Assert.DoesNotContain(PadCompetitive.UsbPower, gpu);
        Assert.DoesNotContain(PadCompetitive.UsbMsi, gpu);
    }

    [Fact]
    public void Nivel_maior_inclui_o_menor_sem_repetir()
    {
        var levels = Enum.GetValues<CompetitiveLevel>().OrderBy(l => l).Select(l => PerfPlan.TweakIds(Everything, l)).ToList();
        for (int i = 1; i < levels.Count; i++) Assert.Empty(levels[i - 1].Except(levels[i]));
        Assert.Equal(levels[^1].Distinct().Count(), levels[^1].Count);
        Assert.DoesNotContain(PadCompetitive.UsbMsi, levels[0]);
        Assert.DoesNotContain("game-msi-mode", levels[1]);
    }

    [Fact]
    public void Desfazer_nao_mexe_nos_ajustes_gerais_do_windows()
    {
        Assert.Contains(PerfPlan.MousePower, PerfPlan.UndoIds);
        Assert.Contains(PadCompetitive.UsbPower, PerfPlan.UndoIds);
        Assert.DoesNotContain("power-usb-suspend", PerfPlan.UndoIds);
        Assert.DoesNotContain("game-mmcss", PerfPlan.UndoIds);
    }

    [Theory]
    [InlineData(UsbUse.Controller, PerfTarget.Pad)]
    [InlineData(UsbUse.BluetoothAdapter, PerfTarget.Pad)]
    [InlineData(UsbUse.Mouse, PerfTarget.Mouse)]
    [InlineData(UsbUse.Keyboard, PerfTarget.Keyboard)]
    [InlineData(UsbUse.Webcam, PerfTarget.Usb)]
    [InlineData(UsbUse.None, PerfTarget.None)]
    public void Porta_marca_o_aparelho_que_esta_nela(UsbUse use, PerfTarget target) => Assert.Equal(target, PerfPlan.TargetOf(use));

    [Theory]
    [InlineData(@"USB\VID_046D&PID_C08B\5&1A2B", "VID_046D&PID_C08B")]
    [InlineData(@"usb\vid_046d&pid_c08b&mi_00\6&3", "VID_046D&PID_C08B")]
    [InlineData(@"USB\VID_046D", null)]
    [InlineData(@"PCI\VEN_10DE&DEV_2684", null)]
    [InlineData(null, null)]
    public void Endereco_do_windows_vira_o_codigo_do_aparelho(string? id, string? expected) => Assert.Equal(expected, PerfPlan.HardwareId(id));

    [Fact]
    public void Teclado_so_da_numero_com_teclas_suficientes()
    {
        Assert.Null(PerfPlan.KeyboardMs(Enumerable.Range(0, 10).Select(i => i * 8.0).ToList()));
        // teclado de 125 Hz: as teclas chegam em múltiplos de 8 ms
        var times = new List<double> { 0 };
        for (int i = 0; i < 80; i++) times.Add(times[^1] + 8 * (1 + i % 3));
        Assert.Equal(8.0, PerfPlan.KeyboardMs(times));
    }

    [Fact]
    public void Telas_novas_seguem_o_plano_das_antigas()
    {
        var lite = FeaturePolicy.RequiredPlan("mbc-overview");
        foreach (string key in new[] { "mbc-perf", "mouse-aim", "mbc-kbm" }) Assert.Equal(lite, FeaturePolicy.RequiredPlan(key));
    }

    // ------------------------------------------------------------ trocar botões com gatilho

    private static PadState Map(PadState s, params (string From, string To)[] remap)
    {
        var e = new EmulationSettings();
        foreach (var (from, to) in remap) e.Remap[from] = to;
        return PadMapper.Map(s, e);
    }

    [Fact]
    public void Botao_trocado_por_gatilho_aperta_ate_o_fundo()
    {
        var o = Map(PadState.Empty with { Buttons = PadButtons.R1 }, ("R1", "R2"));
        Assert.Equal(1, o.R2);
        Assert.Equal((PadButtons)0, o.Buttons & PadButtons.R1);
    }

    [Fact]
    public void Gatilho_trocado_por_botao_vira_botao_e_solta_o_gatilho()
    {
        var o = Map(PadState.Empty with { Buttons = PadButtons.R2, R2 = 1 }, ("R2", "Cross"));
        Assert.Equal(0, o.R2);
        Assert.NotEqual((PadButtons)0, o.Buttons & PadButtons.Cross);
        Assert.Equal((PadButtons)0, o.Buttons & PadButtons.R2);
    }

    [Fact]
    public void Gatilhos_invertidos_levam_a_forca_de_um_para_o_outro()
    {
        var o = Map(PadState.Empty with { L2 = 1 }, ("L2", "R2"), ("R2", "L2"));
        Assert.Equal(1, o.R2);
        Assert.Equal(0, o.L2);
    }

    [Fact]
    public void Gatilho_desligado_nao_chega_no_jogo()
    {
        var o = Map(PadState.Empty with { Buttons = PadButtons.L2, L2 = 1 }, ("L2", "None"));
        Assert.Equal(0, o.L2);
        Assert.Equal((PadButtons)0, o.Buttons);
    }

    // ------------------------------------------------------------ perfis

    [Fact]
    public void Perfil_salvo_guarda_o_analogico_direito_separado()
    {
        var e = new EmulationSettings { L2 = new TriggerTuning { Deadzone = 25 } };
        PadProfiles.ApplyTo(e, new PadProfile { Deadzone = 8, Sensitivity = 100, RightDeadzone = 5, RightSensitivity = 115, TriggerDeadzone = 3 });
        Assert.Equal((8, 100), (e.Left.Deadzone, e.Left.Sensitivity));
        Assert.Equal((5, 115), (e.Right.Deadzone, e.Right.Sensitivity));
        Assert.Null(e.L2.Deadzone);   // o valor antigo do gatilho não esconde o do perfil
        PadProfiles.ApplyTo(e, PadProfiles.Defaults[0]);
        Assert.Equal(e.Left.Deadzone, e.Right.Deadzone);
    }

    [Fact]
    public void Call_of_duty_continua_escolhido_depois_de_mexer_na_mira()
    {
        var s = new KbmSettings();
        Assert.False(KbmPresets.CallOfDuty.IsChosen(s));
        KbmPresets.CallOfDuty.ApplyTo(s);
        s.Sensitivity = 40;
        Assert.False(KbmPresets.CallOfDuty.Matches(s));
        Assert.True(KbmPresets.CallOfDuty.IsChosen(s));
    }
}
