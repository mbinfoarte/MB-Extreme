using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Network;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>"Ping e rotas": um destino e um botão; ping, TCPing e a rota saem juntos na mesma tela.</summary>
public sealed partial class NetCenterPage
{
    /// <summary>Uma medição que se repete a cada segundo (ping ou TCPing), com o gráfico e as últimas respostas.</summary>
    private sealed class Probe
    {
        public HopStats Stats = new() { Hop = 1 };
        public readonly List<double> Values = new();
        public readonly List<string> Lines = new();
        public readonly AreaChart Chart = new() { Height = 110, Maximum = 50 };
        public readonly TextBlock Big = new() { Text = "—", FontSize = 26, FontWeight = FontWeights.Bold };
        public readonly TextBlock Summary = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) };
        public readonly TextBlock Out = new() { FontFamily = new FontFamily("Consolas"), FontSize = 12, Margin = new Thickness(0, 8, 0, 0) };

        public void Reset()
        {
            Stats = new HopStats { Hop = 1 };
            Values.Clear();
            Lines.Clear();
            Chart.Values = null;
            Big.Text = "—";
            Summary.Text = "Medindo...";
            Out.Text = "";
        }

        public void Add(double? ms)
        {
            Stats.Add(ms);
            Values.Add(ms ?? 0);
            if (Values.Count > 60) Values.RemoveAt(0);
            Lines.Insert(0, ms is { } v ? $"{DateTime.Now:HH:mm:ss}  {v,6:0.0} ms" : $"{DateTime.Now:HH:mm:ss}  sem resposta");
            if (Lines.Count > 5) Lines.RemoveAt(5);
            Chart.Maximum = Math.Max(50, Values.Max() * 1.2);
            Chart.Values = Values.ToList();
            Big.Text = Stats.Received > 0 ? $"{Stats.Average:0.0} ms" : "sem resposta";
            Summary.Text = (Stats.Received > 0 ? $"Mínimo {Stats.BestOrZero:0.0} · máximo {Stats.Worst:0.0} · variação {Stats.Jitter:0.0} ms\n" : "") +
                $"Perda {Stats.LossPercent:0.#}% · {Stats.Received} de {Stats.Sent} respostas";
            Out.Text = string.Join("\n", Lines);
        }
    }

    private CancellationTokenSource? _pingCts;
    private int _tcpPort = 443;
    private string _routeText = "";
    private readonly Probe _pingProbe = new(), _tcpProbe = new();
    private readonly ContentControl _routeView = new();

    private bool Pinging => _pingCts is { IsCancellationRequested: false };

    private UIElement PingRouteSection()
    {
        var page = PageTop("Ping e rotas", "Digite o destino e clique em Medir. O MB mostra o ping, o TCPing e o caminho até lá, tudo junto.");

        var hostBox = new TextBox { Text = _routeHost, Width = 340, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center, IsEnabled = !Pinging,
            ToolTip = "Site, endereço ou IP. Para testar outra porta no TCPing, escreva no fim: exemplo.com:3074" };
        System.Windows.Automation.AutomationProperties.SetName(hostBox, "Destino");
        hostBox.TextChanged += (_, _) => _routeHost = hostBox.Text.Trim();
        hostBox.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && !Pinging) await MeasureAllAsync(); };
        var go = Pinging ? Btn("Parar", () => { StopPing(); Show("pingroute"); return Task.CompletedTask; }, true)
                         : Btn("Medir", async () => await MeasureAllAsync(), true);
        Button Quick(string name, string host)
        {
            var b = Btn(name, () => { _routeHost = host; Show("pingroute"); return Task.CompletedTask; });
            b.IsEnabled = !Pinging;
            return b;
        }
        page.Children.Add(Panel("Destino", Wrap(hostBox, go, Quick("Cloudflare", "1.1.1.1"), Quick("Google", "www.google.com")), "\uE774"));

        if (_pingProbe.Stats.Sent == 0 && !Pinging)
        {
            page.Children.Add(Muted("Ping: o tempo até o destino. TCPing: o tempo para abrir uma porta, bom para servidores de jogos. Rota: por onde a conexão passa. Nada muda na sua rede.", 12.5));
            return page;
        }

        var two = new Grid();
        two.ColumnDefinitions.Add(new ColumnDefinition());
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        two.ColumnDefinitions.Add(new ColumnDefinition());
        Border Card(string title, Probe p, string glyph) => Panel(title, new StackPanel { Children = { UiTree.Free(p.Big), UiTree.Free(p.Summary), UiTree.Free(p.Chart), UiTree.Free(p.Out) } }, glyph);
        two.Children.Add(Card("Ping", _pingProbe, "\uE9D9"));
        var right = Card($"TCPing · porta {_tcpPort}", _tcpProbe, "\uE968");
        Grid.SetColumn(right, 2);
        two.Children.Add(right);
        page.Children.Add(two);
        PaintRoute();
        page.Children.Add(UiTree.Free(_routeView));
        return page;
    }

    private void PaintRoute()
    {
        if (_routeText.Length > 0)
            _routeView.Content = Panel("Rota", new StackPanel
            {
                Children =
                {
                    Muted(_routeText, 12.5),
                    new ProgressBar { IsIndeterminate = true, Height = 5, Margin = new Thickness(0, 8, 0, 0), Foreground = new SolidColorBrush(Yellow), Background = Brush("Surface2Brush"), BorderThickness = new Thickness(0) },
                },
            }, "\uE816");
        else _routeView.Content = _route is { } r ? RouteResult(r) : Panel("Rota", Muted("O caminho não foi medido até o fim. Clique em Medir de novo.", 12.5), "\uE816");
    }

    private void StopPing()
    {
        _pingCts?.Cancel();
        _pingCts = null;
        _routeText = "";
    }

    private async Task MeasureAllAsync()
    {
        if (NetTarget.Parse(_routeHost) is not { } target) { SetStatus("Digite um site, endereço ou IP válido.", "WarnBrush"); return; }
        StopPing();
        SetStatus("");
        var cts = new CancellationTokenSource();
        _pingCts = cts;
        _tcpPort = target.Port ?? 443;
        _pingProbe.Reset();
        _tcpProbe.Reset();
        _route = null;
        _routeText = "Procurando o caminho. Leva de 20 a 60 segundos...";
        Show("pingroute");

        var token = cts.Token;
        try
        {
            await Task.WhenAll(
                Repeat(_pingProbe, () => NetAnalyzer.PingAsync(target.Host), token),
                Repeat(_tcpProbe, () => NetAnalyzer.TcpPingAsync(target.Host, _tcpPort, 2000, token), token),
                MeasureRouteAsync(target.Host, cts));
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_pingCts, cts)) _pingCts = null;
            if (IsLoaded && _section == "pingroute" && !Pinging) Show("pingroute");
        }
    }

    private static async Task Repeat(Probe probe, Func<Task<double?>> measure, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            double? ms = await measure();
            if (token.IsCancellationRequested) return;
            probe.Add(ms);
            await Task.Delay(1000, token);
        }
    }

    private async Task MeasureRouteAsync(string host, CancellationTokenSource owner)
    {
        var token = owner.Token;
        // só a medição atual pinta a tela: uma parada não pode apagar o texto da que começou depois
        bool Mine() => ReferenceEquals(_pingCts, owner);
        var progress = new Progress<string>(s => { if (Mine() && _routeText.Length > 0) { _routeText = s; PaintRoute(); } });
        try
        {
            var route = await Task.Run(() => RouteProbe.RunAsync(host, _tcpPort, 20, 3, progress, token), token);
            if (Mine()) _route = route;
        }
        catch (Exception ex) when (ex is System.Net.NetworkInformation.NetworkInformationException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            if (Mine()) SetStatus("Não foi possível medir a rota: " + ex.Message, "WarnBrush");
        }
        finally
        {
            if (Mine()) { _routeText = ""; PaintRoute(); }
        }
    }
}
