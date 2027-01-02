using System.Windows;
using System.Windows.Threading;
using MBExtreme.Core.Licensing;
using MBExtreme.Core.Remote;
using MBExtreme.UI.Controls;
using MBExtreme.UI.Pages;

namespace MBExtreme.UI;

/// <summary>
/// Atendimentos do administrador: conectar num computador já começa a contar o tempo no servidor; quando a janela do acesso fecha, o fim
/// é marcado sozinho e abre a janela com o resumo, o valor e o recibo.
/// </summary>
internal static class AdminSessions
{
    private sealed record Open(string Id, CentralPc Pc, string Group);

    private static readonly List<Open> Running = new();
    private static readonly DispatcherTimer Watch = new() { Interval = TimeSpan.FromSeconds(2) };
    private static bool _seenWindow, _hooked, _ending;
    private static int _gone;

    /// <summary>Mudou alguma coisa nos atendimentos (as telas abertas se atualizam).</summary>
    public static event Action? Changed;

    public static bool IsRunning(string deviceId) => Running.Any(r => r.Pc.DeviceId == deviceId);

    /// <summary>Abre o acesso no computador do cliente, que aceita na tela dele. Devolve o texto e a cor para mostrar.</summary>
    public static async Task<(string Text, string Brush)> ConnectAsync(CentralPc pc, string group, bool files = false)
    {
        if (!RustDeskHost.IsInstalled) return ("Ative o acesso remoto neste PC primeiro, em Suporte.", "WarnBrush");
        try { RustDeskHost.Connect(pc.RustdeskId, null, files); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return ("Não foi possível abrir a conexão: " + ex.Message, "BadBrush");
        }
        string who = pc.Name.Length > 0 ? pc.Name : pc.PcName;
        if (IsRunning(pc.DeviceId)) return ($"Pedido de acesso enviado para {who}.", "OkBrush");
        try
        {
            var s = await InviteApi.Central.CallAsync<SessionStarted>("startSession", new { deviceId = pc.DeviceId });
            Running.Add(new(s.Id, pc, group));
            Begin();
            Changed?.Invoke();
            return ($"Pedido de acesso enviado para {who}. O tempo já está contando.", "OkBrush");
        }
        catch (LicenseNetworkException ex) { return ($"Pedido enviado para {who}, mas o tempo não está contando: {ex.Message}", "WarnBrush"); }
    }

    /// <summary>Conecta a partir de um aviso, que só traz o número do computador.</summary>
    public static async Task ConnectByDeviceAsync(string deviceId)
    {
        string text, brush;
        try
        {
            var data = await InviteApi.Central.CallAsync<CentralPcs>("computers");
            var pc = data.Items.FirstOrDefault(p => p.DeviceId == deviceId);
            (text, brush) = pc is null ? ("Este computador não está mais na lista.", "WarnBrush")
                : await ConnectAsync(pc, data.Groups.FirstOrDefault(g => g.Devices.Contains(deviceId))?.Name ?? "");
        }
        catch (LicenseNetworkException ex) { (text, brush) = (ex.Message, "BadBrush"); }
        if (brush != "OkBrush") MessageBox.Show(text, "MB Extreme", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void Begin()
    {
        if (!_hooked) { _hooked = true; Watch.Tick += async (_, _) => await TickAsync(); }
        _gone = 0;
        if (Watch.IsEnabled) return;
        _seenWindow = false;
        Watch.Start();
    }

    private static async Task TickAsync()
    {
        if (_ending) return;
        if (RustDeskHost.ViewerOpen()) { _seenWindow = true; _gone = 0; return; }
        // a janela pisca ao trocar de conexão: só conta como fim depois de 6 segundos sem ela
        if (!_seenWindow || ++_gone < 3) return;
        Watch.Stop();
        _ending = true;
        try
        {
            foreach (var r in Running.ToList()) await EndAsync(r.Id, r.Pc.PcName, r.Group.Length > 0 ? r.Group : r.Pc.Name);
        }
        finally { _ending = false; if (Running.Count > 0) Begin(); }
    }

    /// <summary>Encerra um atendimento (sozinho ao desconectar, ou pelo botão Encerrar) e abre a janela do resumo.</summary>
    public static async Task EndAsync(string id, string pcName, string customer)
    {
        Running.RemoveAll(r => r.Id == id);
        try
        {
            var stop = await InviteApi.Central.CallAsync<SessionStopped>("stopSession", new { id });
            if (stop.EndedAt - stop.StartedAt < 60_000)
            {
                // o cliente não aceitou ou foi engano: não vira atendimento
                await InviteApi.Central.DoAsync("deleteSession", new { id });
                CornerToast.Show(new("Atendimento não registrado", $"{pcName}: durou menos de 1 minuto.", Seconds: 8));
            }
            else await FinishAsync(id);
        }
        catch (LicenseNetworkException ex)
        {
            CornerToast.Show(new("O fim do atendimento não foi guardado", $"{customer}: {ex.Message} Encerre em Conta › Atendimentos.", "Abrir", () => MainWindow.Current?.OpenFromToast("adm-service"), Seconds: 60));
        }
        Changed?.Invoke();
    }

    /// <summary>Janela "Atendimento encerrado" de um atendimento já terminado.</summary>
    private static async Task FinishAsync(string id)
    {
        var data = await InviteApi.Central.CallAsync<CentralSessions>("sessions");
        if (data.Items.FirstOrDefault(s => s.Id == id) is { } session) SessionEndWindow.Open(session, data.Hourly);
    }

    internal static void Refresh() => Changed?.Invoke();
}

/// <summary>
/// Avisos ao administrador: pergunta ao servidor a cada minuto o que chegou. Pedido de ajuda aparece no canto da tela com som e o botão
/// Conectar; os outros só no canto. Mostra quantos ainda não foram vistos ao lado de Notificações.
/// </summary>
internal static class AdminPulse
{
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private static readonly HashSet<string> Shown = new();
    private static long _since;
    private static bool _busy, _hooked;

    public static void Start()
    {
        if (!_hooked) { _hooked = true; Timer.Tick += async (_, _) => await CheckAsync(); }
        if (Timer.IsEnabled) return;
        _since = DateTimeOffset.UtcNow.AddMinutes(-30).ToUnixTimeMilliseconds();   // o que chegou enquanto o programa estava fechado, sem despejar o dia todo
        Timer.Start();
        _ = CheckAsync();
    }

    public static void Stop() => Timer.Stop();

    public static async Task CheckAsync()
    {
        if (_busy || !InviteApi.Ready) return;
        _busy = true;
        try
        {
            var p = await InviteApi.Central.CallAsync<CentralPulse>("pulse", new { since = _since });
            MainWindow.Current?.ShowNoticeCount(p.Unread);
            foreach (var n in p.Items.OrderBy(n => n.AtMs))
            {
                _since = Math.Max(_since, n.AtMs);
                // o mesmo computador pode pedir ajuda de novo: a hora entra na conferência
                if (!Shown.Add(n.Id + n.AtMs)) continue;
                CornerToast.Show(n.Kind == "ajuda"
                    ? new(n.Title, n.Text, "Conectar", () => _ = AdminSessions.ConnectByDeviceAsync(n.DeviceId), "Depois", Seconds: 60, Urgent: true)
                    : new(n.Title, n.Text, "Ver", () => MainWindow.Current?.OpenFromToast("adm-notices"), "Fechar", Seconds: 10));
            }
        }
        catch (NotAdminException) { Timer.Stop(); }
        catch (LicenseNetworkException) { /* sem internet: tenta no próximo minuto */ }
        finally { _busy = false; }
    }
}
