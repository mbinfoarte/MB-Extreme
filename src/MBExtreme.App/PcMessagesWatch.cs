using System.Net.Http;
using System.Windows.Threading;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI;

/// <summary>Mensagens da MB InfoArte para este PC: procura a cada 10 minutos e mostra cada uma só uma vez, no canto da tela.</summary>
internal static class PcMessagesWatch
{
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private static readonly HashSet<string> Queued = new();
    private static bool _busy;

    public static void Start()
    {
        if (Timer.IsEnabled || App.TourMode || !AppServices.License.Config.Configured) return;
        Timer.Tick += async (_, _) => { Timer.Interval = TimeSpan.FromMinutes(10); await CheckAsync(); };
        Timer.Start();
    }

    private static async Task CheckAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            // "Novidades" desligado no sino vale também aqui; aviso importante aparece sempre
            bool news = !AppServices.Settings.NoticesOff.Contains(nameof(MBExtreme.Core.Notices.NoticeKind.News));
            foreach (var m in (await InviteApi.Client.MessagesAsync(License, InviteApi.Device)).OrderBy(m => m.StartAt))
            {
                if (AppServices.Settings.MessagesSeen.Contains(m.Id) || (!news && m.Kind != "aviso") || !Queued.Add(m.Id)) continue;
                CornerToast.Show(new(m.Title, m.Text, m.Button, () => Open(m), Shown: () => Seen(m), Seconds: 30));
            }
        }
        catch (Exception ex) when (ex is LicenseNetworkException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { /* sem internet: tenta depois */ }
        finally { _busy = false; }
    }

    private static string? License => InviteApi.Ready ? InviteApi.License : null;

    private static void Seen(PcMessage m)
    {
        var seen = AppServices.Settings.MessagesSeen;
        seen.Add(m.Id);
        if (seen.Count > 50) seen.RemoveRange(0, seen.Count - 50);
        AppServices.Settings.Save();
        _ = ReportAsync(m.Id, false);
    }

    private static async Task ReportAsync(string id, bool clicked)
    {
        try { await InviteApi.Client.MessageShownAsync(License, InviteApi.Device, id, clicked); }
        catch (Exception ex) when (ex is LicenseNetworkException or HttpRequestException or TaskCanceledException) { }
    }

    private static void Open(PcMessage m)
    {
        _ = ReportAsync(m.Id, true);
        switch (m.Link)
        {
            case "whatsapp": InviteApi.Open(AppServices.Channel.WhatsAppLink("Olá! Vi a mensagem no MB Extreme: " + m.Title) ?? "https://wa.me/"); break;
            case "planos": MainWindow.Current?.OpenFromToast("license"); break;
            case "tela" when NavigationMap.SideKeyOf(m.Screen) is not null && !NavigationMap.IsAdmin(m.Screen): MainWindow.Current?.OpenFromToast(m.Screen); break;
            default: MainWindow.Current?.OpenFromToast("home"); break;
        }
    }
}
