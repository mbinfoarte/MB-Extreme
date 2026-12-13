using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Network;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>"Ping e rotas": o antigo Analisador (ping e TCPing) e o rastreio de rotas numa tela só, com um campo de destino.</summary>
public sealed partial class NetCenterPage
{
    private int _prMode;   // 0 Ping, 1 TCPing, 2 Rota
    private string _prPort = "443";
    private CancellationTokenSource? _pingCts;
    private readonly List<double> _pingValues = new();
    private readonly List<string> _pingLines = new();
    private string _pingSummary = "";
    private readonly AreaChart _pingChart = new() { Height = 120, Maximum = 100 };
    private readonly TextBlock _pingOut = new() { FontFamily = new FontFamily("Consolas"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };

    private bool Pinging => _pingCts is { IsCancellationRequested: false };

    private UIElement PingRouteSection()
    {
        var page = PageTop("Ping e rotas", "Ping mede o tempo até o destino. TCPing mede o tempo para abrir uma porta (bom para servidores de jogos). Rota mostra o caminho salto a salto, com perda e tempo.");

        var hostBox = new TextBox { Text = _routeHost, Width = 280, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Site, endereço ou IP. Pode colar o endereço do navegador." };
        hostBox.TextChanged += (_, _) => _routeHost = hostBox.Text.Trim();
        var portBox = new TextBox { Text = _prPort, Width = 70, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Porta (só TCPing)" };
        portBox.TextChanged += (_, _) => _prPort = portBox.Text.Trim();

        var dest = Wrap(hostBox,
            Btn("Google", () => { _routeHost = "www.google.com"; Show("pingroute"); return Task.CompletedTask; }),
            Btn("Cloudflare", () => { _routeHost = "1.1.1.1"; Show("pingroute"); return Task.CompletedTask; }));
        var modes = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        string[] names = { "Ping", "TCPing", "Rota" };
        for (int i = 0; i < names.Length; i++)
        {
            int m = i;
            var b = Btn(names[i], () => { if (_prMode != m) { StopPing(); _prMode = m; } Show("pingroute"); return Task.CompletedTask; }, i == _prMode);
            b.Margin = new Thickness(0, 0, 6, 8);
            modes.Children.Add(b);
        }
        if (_prMode == 1)
        {
            modes.Children.Add(new TextBlock { Text = "Porta", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 8), Foreground = Brush("MutedBrush") });
            modes.Children.Add(portBox);
        }
        var go = _prMode == 2
            ? Btn("Executar rastreio", async () => await RunRouteAsync(), true)
            : Pinging ? Btn("Parar", () => { StopPing(); Show("pingroute"); return Task.CompletedTask; }, true)
                      : Btn("Iniciar", async () => await RunPingAsync(), true);
        go.Margin = new Thickness(10, 0, 0, 8);
        modes.Children.Add(go);
        page.Children.Add(Panel("Destino", new StackPanel { Children = { dest, modes } }, ""));

        if (_prMode == 2)
        {
            if (_route is { } r) page.Children.Add(RouteResult(r));
            else page.Children.Add(Muted("Clique em \"Executar rastreio\". Leva de 20 a 60 segundos e não muda nada na rede.", 12.5));
            return page;
        }

        if (_pingValues.Count == 0 && !Pinging)
        {
            page.Children.Add(Muted(_prMode == 1
                ? "Clique em \"Iniciar\". O MB abre a porta do destino uma vez por segundo e mostra o tempo. Clique em \"Parar\" quando quiser."
                : "Clique em \"Iniciar\". O MB mede o tempo até o destino uma vez por segundo. Clique em \"Parar\" quando quiser.", 12.5));
            return page;
        }
        _pingOut.Text = string.Join("\n", _pingLines) + (_pingSummary.Length > 0 ? "\n\n" + _pingSummary : "");
        page.Children.Add(Panel(_prMode == 1 ? $"TCPing · porta {_prPort}" : "Ping", new StackPanel { Children = { UiTree.Free(_pingChart), UiTree.Free(_pingOut) } }, ""));
        return page;
    }

    private void StopPing()
    {
        _pingCts?.Cancel();
        _pingCts = null;
    }

    private async Task RunPingAsync()
    {
        if (NetTarget.Parse(_routeHost) is not { } target) { SetStatus("Digite um site, endereço ou IP válido.", "WarnBrush"); return; }
        int port = 0;
        if (_prMode == 1)
        {
            if (target.Port is { } typed) _prPort = typed.ToString();
            if (!int.TryParse(_prPort, out port) || port is < 1 or > 65535) { SetStatus("Porta inválida (1 a 65535).", "WarnBrush"); return; }
        }
        StopPing();
        var cts = new CancellationTokenSource();
        _pingCts = cts;
        _pingValues.Clear();
        _pingLines.Clear();
        _pingSummary = "";
        _pingChart.Values = null;
        Show("pingroute");

        var stats = new HopStats { Hop = 1 };
        var token = cts.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                double? ms = _prMode == 1 ? await NetAnalyzer.TcpPingAsync(target.Host, port, 2000, token) : await NetAnalyzer.PingAsync(target.Host);
                if (token.IsCancellationRequested) break;
                stats.Add(ms);
                _pingValues.Add(ms ?? 0);
                if (_pingValues.Count > 60) _pingValues.RemoveAt(0);
                _pingLines.Add(ms is { } v ? $"{DateTime.Now:HH:mm:ss}  {v,6:0.0} ms" : $"{DateTime.Now:HH:mm:ss}  sem resposta");
                if (_pingLines.Count > 8) _pingLines.RemoveAt(0);
                _pingSummary = $"Enviados {stats.Sent} · recebidos {stats.Received} · perda {stats.LossPercent:0.#}%" +
                    (stats.Received > 0 ? $"\nmín {stats.BestOrZero:0.0} · média {stats.Average:0.0} · máx {stats.Worst:0.0} ms · variação {stats.Jitter:0.0} ms" : "");
                _pingChart.Maximum = Math.Max(50, _pingValues.Max() * 1.2);
                _pingChart.Values = _pingValues.ToList();
                _pingOut.Text = string.Join("\n", _pingLines) + "\n\n" + _pingSummary;
                await Task.Delay(1000, token);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_pingCts, cts)) _pingCts = null;
            if (IsLoaded && _section == "pingroute") Show("pingroute");
        }
    }
}
