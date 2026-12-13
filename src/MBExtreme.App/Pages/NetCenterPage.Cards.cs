using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Licensing;
using MBExtreme.Core.NetDiag;
using MBExtreme.Core.Network;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Cartões da Visão geral que antes eram telas: DNS (mede sozinho a cada 3 minutos), Internet (só quando a pessoa clica, porque gasta
/// banda) e Wi-Fi (só lê a lista que o Windows já tem, sem forçar varredura, para não dar pico de ping no jogo).
/// </summary>
public sealed partial class NetCenterPage
{
    private static readonly HttpClient SpeedHttp = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly TimeSpan WifiInterval = TimeSpan.FromMinutes(2);

    private readonly ContentControl _dnsHost = new(), _speedHost = new(), _wifiHost = new();
    private DateTime? _dnsAt, _wifiAt;
    private bool _dnsRunning, _wifiReading, _noWifi;
    private IReadOnlyList<string> _nicDns = Array.Empty<string>();

    private readonly SpeedHistory _speedHistory = new();
    private SpeedResult? _speedLast;
    private bool _speedLoaded;
    private CancellationTokenSource? _speedCts;
    private string _speedStage = "";
    private double? _speedLive;

    /// <summary>Chamado a cada segundo pelo relógio do ao vivo: DNS a cada 3 minutos e Wi-Fi a cada 2, sem atrapalhar nada.</summary>
    private void AutoChecks()
    {
        if (!_dnsRunning && (_dnsAt is null || DateTime.Now - _dnsAt >= DnsLive.Interval)) _ = RunDnsQuietAsync();
        if (!_noWifi && !_wifiReading && (_wifiAt is null || DateTime.Now - _wifiAt >= WifiInterval)) _ = ReadWifiQuietAsync();
    }

    private async Task RunDnsQuietAsync()
    {
        _dnsRunning = true;
        if (IsLoaded && _section == "overview") _dnsHost.Content = DnsCard();
        try
        {
            var probe = new SystemNetProbe();
            _nicDns = await Task.Run(() => NetDiagRunner.PickPrimary(probe.Interfaces())?.Dns ?? (IReadOnlyList<string>)Array.Empty<string>());
            int? cache = await Task.Run(NetCenterProbe.DnsCacheEntries);
            _dns = await Task.Run(() => DnsSuite.RunAsync(probe, _nicDns, cache, CancellationToken.None));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Net.Sockets.SocketException or System.Net.NetworkInformation.NetworkInformationException) { }
        finally
        {
            _dnsAt = DateTime.Now;
            _dnsRunning = false;
            if (IsLoaded && _section == "overview") _dnsHost.Content = DnsCard();
        }
    }

    private async Task ReadWifiQuietAsync()
    {
        _wifiReading = true;
        try
        {
            var scan = await Task.Run(() => NetCenterProbe.ScanWifi(fresh: false));
            if (scan is null) _noWifi = true;   // sem placa Wi-Fi ou serviço desligado: não tenta de novo
            else { _wifi = scan; _wifiA = WifiRules.Analyze(scan); }
        }
        finally
        {
            _wifiAt = DateTime.Now;
            _wifiReading = false;
            if (IsLoaded && _section == "overview") _wifiHost.Content = WifiCard();
        }
    }

    /// <summary>Botão pequeno de ícone com um nome curto embaixo dos cartões.</summary>
    private Button IconBtn(string glyph, string text, Func<Task> click, string? tip = null)
    {
        var b = new Button
        {
            Style = (Style)FindResource("GhostButton"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 10, 6, 0), ToolTip = tip ?? text,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children =
            {
                new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = new SolidColorBrush(Yellow), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = text, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center },
            } },
        };
        b.Click += async (_, _) => await click();
        return b;
    }

    // ---------------------------------------------------------------- DNS

    private UIElement DnsCard()
    {
        var st = new StackPanel();
        if (_dns is not { } d)
        {
            st.Children.Add(Muted(_dnsRunning ? "Medindo os servidores DNS..." : "A medição começa em instantes.", 12.5));
            return st;
        }
        var s = DnsLive.From(d, _nicDns);
        if (s.Current is { } cur)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var ms = new TextBlock { Text = $"{cur.Ms:0} ms", FontFamily = new FontFamily("Consolas"), FontSize = 13, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(s.CurrentIsBest ? Green : Yellow) };
            DockPanel.SetDock(ms, Dock.Right);
            row.Children.Add(ms);
            row.Children.Add(new TextBlock { Text = "Seu DNS: " + cur.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            st.Children.Add(row);
        }
        if (s.Best.Count > 0)
        {
            st.Children.Add(new TextBlock { Text = "Mais rápidos agora", FontSize = 12, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 2, 0, 0) });
            double max = Math.Max(1, s.Best.Max(b => b.Ms));
            if (s.Current is { } c0) max = Math.Max(max, c0.Ms);
            for (int i = 0; i < s.Best.Count; i++)
                st.Children.Add(Bar(s.Best[i].Name, $"{s.Best[i].Ms:0} ms", s.Best[i].Ms / max, i == 0 ? Green : Yellow));
        }
        st.Children.Add(new TextBlock { Text = DnsLive.Advice(s), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        st.Children.Add(Muted(_dnsRunning ? "Medindo de novo..." : $"Medido às {_dnsAt:HH:mm}. Mede sozinho a cada 3 minutos.", 11));

        string? need = NetCenterAccess.SectionPlan("dns");
        st.Children.Add(Wrap(
            IconBtn("", "Testar agora", () => _dnsRunning ? Task.CompletedTask : RunDnsQuietAsync()),
            IconBtn("", "Limpar cache", async () =>
            {
                if (Has(NetCenterAccess.RepairPlan(RepairKind.FlushDns))) await RepairAsync(RepairKind.FlushDns); else Show("repair");
            }, "Apaga os nomes de sites guardados no PC. Não muda nada na rede."),
            IconBtn("", "Trocar DNS", () => { Show("dns"); return Task.CompletedTask; }, Has(need) ? "Escolher outro servidor DNS" : "Recurso dos planos pagos")));
        return st;
    }

    // ---------------------------------------------------------------- Internet

    private UIElement SpeedCard()
    {
        if (!_speedLoaded)
        {
            _speedLoaded = true;
            try { _speedLast = _speedHistory.Load().LastOrDefault(); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        }
        bool running = _speedCts is not null;
        var r = _speedLast;
        static string Num(double? v) => v is { } x ? (x >= 100 ? x.ToString("0") : x.ToString("0.#")) : "—";
        var st = new StackPanel();
        var g = new UniformGrid2();
        g.Add(Mini("Download", running && _speedStage.StartsWith("Download") && _speedLive is { } dl ? Num(dl) : Num(r?.DownloadMbps), "Mbps", Colors.White));
        g.Add(Mini("Upload", running && _speedStage.StartsWith("Upload") && _speedLive is { } ul ? Num(ul) : Num(r?.UploadMbps), "Mbps", Colors.White));
        g.Add(Mini("Ping", Num(r?.PingMs), "ms", r?.PingMs is > 80 ? Orange : Colors.White));
        g.Add(Mini("Variação", Num(r?.JitterMs), "ms", r?.JitterMs is > 20 ? Orange : Colors.White));
        st.Children.Add(g.Grid);
        st.Children.Add(new TextBlock
        {
            Text = running ? _speedStage : r is null ? "Nenhum teste ainda." : $"Último teste: {r.At.LocalDateTime:dd/MM 'às' HH:mm}",
            FontSize = 12, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
            Foreground = running ? new SolidColorBrush(Yellow) : Brush("MutedBrush"),
        });
        if (running) st.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 6, 0, 0), Foreground = new SolidColorBrush(Yellow), Background = Brush("Surface2Brush"), BorderThickness = new Thickness(0) });
        var go = running
            ? Btn("Parar", () => { _speedCts?.Cancel(); return Task.CompletedTask; })
            : Btn("Iniciar teste", async () => await RunSpeedAsync(), true);
        go.Margin = new Thickness(0, 10, 8, 0);
        st.Children.Add(Wrap(go, IconBtn("", "Histórico e servidores", () => { Show("speedtest"); return Task.CompletedTask; })));
        st.Children.Add(Muted("Só roda quando você clica: o teste usa a internet toda por uns 20 segundos.", 11));
        return st;
    }

    private void PaintSpeed()
    {
        if (IsLoaded && _section == "overview") _speedHost.Content = SpeedCard();
    }

    private async Task RunSpeedAsync()
    {
        if (_speedCts is not null) return;
        var cts = new CancellationTokenSource();
        _speedCts = cts;
        var token = cts.Token;
        var test = new SpeedTest(SpeedHttp);
        const int connections = 4;
        _speedLive = null;
        try
        {
            _speedStage = "Medindo o ping..."; PaintSpeed();
            var (ping, jitter) = await test.LatencyAsync(12, token);
            if (ping is null) { _speedStage = ""; SetStatus("O servidor de teste não respondeu. Confira a internet.", "BadBrush"); return; }
            _speedLast = new SpeedResult(DateTimeOffset.Now, null, null, ping, jitter, null, null, connections);
            var live = new Progress<double>(v => { _speedLive = v; PaintSpeed(); });
            _speedStage = "Download: medindo por 10 segundos..."; PaintSpeed();
            var (down, loaded) = await test.DownloadWithLoadedPingAsync(connections, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8), live, token);
            _speedLast = _speedLast with { DownloadMbps = down, LoadedPingMs = loaded };
            _speedLive = null;
            _speedStage = "Upload: medindo por 10 segundos..."; PaintSpeed();
            var up = await test.UploadAsync(connections, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8), live, token);
            _speedLast = _speedLast with { UploadMbps = up, At = DateTimeOffset.Now };
            try { _speedHistory.Add(_speedLast); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
            _events.Add(DateTimeOffset.Now, $"Teste de internet: {down:0} Mbps de download, {up:0} de upload");
            SetStatus("Teste de internet pronto.", "OkBrush");
        }
        catch (OperationCanceledException) { SetStatus("Teste de internet parado.", "WarnBrush"); }
        catch (HttpRequestException ex) { SetStatus("Não foi possível testar: " + ex.Message, "BadBrush"); }
        finally
        {
            _speedCts = null;
            _speedStage = "";
            _speedLive = null;
            PaintSpeed();
        }
    }

    // ---------------------------------------------------------------- Wi-Fi

    private UIElement WifiCard()
    {
        bool cableByDiag = _diag?.Evidence.Primary is { IsWifi: false };
        if (_noWifi || _wifi is { Current: null } && cableByDiag)
            return OneLine("", "Conexão por cabo. O Wi-Fi não se aplica aqui.");
        if (_wifi is null) return Muted(_wifiReading ? "Lendo o Wi-Fi..." : "O Wi-Fi aparece aqui em instantes.", 12.5);
        if (_wifi.Current is null) return OneLine("", "Wi-Fi ligado, mas sem rede conectada.");
        var st = new StackPanel();
        st.Children.Add(WifiMini());
        if (Has(NetCenterAccess.SectionPlan("wifi")))
            st.Children.Add(Wrap(IconBtn("", "Ver redes vizinhas", () => { Show("wifi"); return Task.CompletedTask; })));
        st.Children.Add(Muted($"Atualiza sozinho a cada 2 minutos, sem forçar varredura (não pesa no jogo). Lido às {_wifiAt:HH:mm}.", 11));
        return st;
    }

    private UIElement OneLine(string glyph, string text) => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Children =
        {
            new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = new SolidColorBrush(Yellow), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = text, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap },
        },
    };
}
