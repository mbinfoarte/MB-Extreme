using System.IO;
using System.Net.Http;
using MBExtreme.UI.Controls;
using System.Management;
using System.Windows.Threading;
using MBExtreme.Core.Remote;
using MBExtreme.Core.Setup;

namespace MBExtreme.UI;

/// <summary>
/// Suporte rápido da MB InfoArte: vem ligado (o instalador e um aviso na tela contam isso) e se desliga em Suporte. Instala o módulo de
/// acesso remoto em segundo plano e avisa a central a cada 2 minutos que este PC está online (ID de acesso, nome do PC e peças; nunca a
/// senha), com ou sem conta. O técnico conecta pedindo aceite: o cliente sempre decide na tela. Quem já tinha recusado continua desligado.
/// </summary>
internal static class SupportPresence
{
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMinutes(2) };
    private static string? _id;
    private static (string Os, string Cpu, string Gpu)? _specs;
    private static bool _started, _sending;

    public static string PrefsFile => SupportPrefs.FileIn(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
    public static SupportPrefs Prefs => SupportPrefs.Load(PrefsFile);

    /// <summary>O programa tem servidor para falar (falso só na versão de testes).</summary>
    public static bool Available => AppServices.License.Config.Configured;

    /// <summary>Chamado uma vez, quando o programa abre (também na bandeja).</summary>
    public static async void Start()
    {
        if (!Available || App.TourMode) return;
        bool startup = await Task.Run(StartWithWindowsOnce);
        var prefs = Prefs;
        bool support = prefs.QuickOn;
        if (prefs.Told) { if (support) Begin(); return; }
        if (!support && !startup) { Save(prefs with { Told = true }); return; }
        // primeiro a pessoa fica sabendo; só um minuto depois o PC aparece para o suporte (dá tempo de desligar)
        string text = (startup ? "O MB Extreme agora abre com o Windows, ao lado do relógio. " : "")
            + (support ? "O suporte rápido está ligado: o nome do PC, as peças e o ID de acesso aparecem para a MB InfoArte. Ninguém entra sem você aceitar. " : "")
            + "Dá para desligar em Suporte.";
        CornerToast.Show(new(support ? "Suporte rápido da MB InfoArte" : "O MB Extreme abre com o Windows", text, "Ver opções", () => MainWindow.Current?.OpenFromToast("support"), "Entendi", Seconds: 45, Shown: async () =>
        {
            Save(Prefs with { Told = true });
            await Task.Delay(TimeSpan.FromMinutes(1));
            if (Prefs.QuickOn) Begin();
        }));
    }

    /// <summary>Liga "abrir com o Windows" uma única vez em quem já usava o programa. Depois disso, só a pessoa muda.</summary>
    private static bool StartWithWindowsOnce()
    {
        var s = AppServices.Settings;
        if (s.StartWithWindowsDecided) return false;
        bool on = !s.StartWithWindows && SetStartup(true);
        s.StartWithWindowsDecided = true;
        s.Save();
        return on;
    }

    /// <summary>Liga ou desliga "abrir com o Windows, ao lado do relógio". Falso se o Windows não deixar.</summary>
    public static bool SetStartup(bool on)
    {
        bool ok = on ? Environment.ProcessPath is { } exe && StartupTask.Enable(exe) : StartupTask.Disable() || !StartupTask.IsEnabled();
        if (!ok) return false;
        var s = AppServices.Settings;
        s.StartWithWindows = on;
        s.StartWithWindowsDecided = true;
        if (on) s.MinimizeToTray = true;
        s.Save();
        return true;
    }

    public static void SetEnabled(bool on)
    {
        var prefs = Prefs;
        Save(prefs with { QuickSupport = on, HelpSince = on ? prefs.HelpSince : null, Told = true });
        if (on) Begin();
        else
        {
            Timer.Stop();
            _started = false;
            if (prefs.Secret.Length == 0 && InviteApi.AccountLicense is null) return;   // este PC nunca apareceu para o suporte
            _ = Task.Run(async () =>
            {
                try { await InviteApi.Client.SupportOptOutAsync(InviteApi.AccountLicense, InviteApi.Device, prefs.Secret); }
                catch (Exception ex) when (ex is MBExtreme.Core.Licensing.LicenseNetworkException or HttpRequestException or TaskCanceledException) { }
            });
        }
    }

    /// <summary>"Pedir ajuda": aparece em destaque para o suporte por 1 hora (ou até cancelar).</summary>
    public static async Task RequestHelpAsync(bool on)
    {
        Save(Prefs with { HelpSince = on ? DateTime.Now : null });
        await SendAsync();
    }

    private static void Begin()
    {
        if (_started) return;
        _started = true;
        Timer.Tick -= OnTick;
        Timer.Tick += OnTick;
        Timer.Start();
        _ = SendAsync();
    }

    private static async void OnTick(object? sender, EventArgs e) => await SendAsync();

    private static async Task SendAsync()
    {
        if (_sending || !Available || !Prefs.QuickOn) return;
        _sending = true;
        try
        {
            if (!RustDeskHost.IsInstalled)
            {
                await RustDeskHost.InstallAsync(new Progress<string>(_ => { }), CancellationToken.None);
                await RustDeskHost.ApplyOptionsAsync(Prefs.Unattended, CancellationToken.None);
            }
            _id ??= await RustDeskHost.GetIdAsync(CancellationToken.None);
            if (_id is null) return;
            _specs ??= await Task.Run(ReadSpecs);
            if (Prefs.Secret.Length == 0) Save(Prefs with { Secret = SupportPrefs.NewSecret() });
            var prefs = Prefs;
            if (!prefs.QuickOn || prefs.Secret.Length == 0) return;   // desligou enquanto instalava, ou não deu para guardar o segredo
            var beat = new SupportBeat(_id, SupportPrefs.Clip(Environment.MachineName, 60), _specs.Value.Os, _specs.Value.Cpu, _specs.Value.Gpu,
                prefs.HelpActive(DateTime.Now), await Task.Run(RustDeskHost.SessionOpen));
            if (beat.InSession && prefs.HelpSince is not null) Save(prefs with { HelpSince = null });   // já está sendo atendido
            await InviteApi.Client.SupportHeartbeatAsync(InviteApi.AccountLicense, InviteApi.Device, prefs.Secret, beat);
        }
        catch (Exception ex) when (ex is MBExtreme.Core.Licensing.LicenseNetworkException or HttpRequestException or TaskCanceledException
                                       or IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // sem internet ou RustDesk ocupado: tenta de novo no próximo ciclo
        }
        finally { _sending = false; }
    }

    private static (string Os, string Cpu, string Gpu) ReadSpecs()
    {
        string os = SupportPrefs.Clip(MBExtreme.Core.Windows.SystemSummary.WindowsName(), 80);
        return (os, SupportPrefs.Clip(First("SELECT Name FROM Win32_Processor"), 80), SupportPrefs.Clip(First("SELECT Name FROM Win32_VideoController"), 80));
    }

    private static string First(string query)
    {
        try
        {
            using var s = new ManagementObjectSearcher(query);
            return s.Get().Cast<ManagementObject>().Select(o => o["Name"] as string).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "";
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return ""; }
    }

    private static void Save(SupportPrefs prefs)
    {
        try { prefs.Save(PrefsFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
