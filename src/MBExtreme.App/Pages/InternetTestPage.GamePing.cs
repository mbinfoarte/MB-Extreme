using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Network;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// "Ping por jogo" (no topo da aba Jogos): escolhe o jogo, mede todos os servidores dele ao mesmo tempo e mostra o melhor em destaque,
/// com a opção de acompanhar o melhor ao vivo. Só mede: não desvia a conexão nem muda nada na rede.
/// </summary>
public sealed partial class InternetTestPage
{
    private string _gpGame = GamePing.Games[0].Id;
    private bool _gpRunning;
    private IReadOnlyList<PingResult> _gpResults = Array.Empty<PingResult>();
    private string _gpResultGame = "";
    private CancellationTokenSource? _gpLive;
    private readonly List<double> _gpLiveValues = new();
    private readonly AreaChart _gpChart = new() { Height = 90, Maximum = 100 };
    private readonly TextBlock _gpLiveText = new() { FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
    private readonly ContentControl _gpHost = new();
    private bool _gpHooked;

    private UIElement GamePingCard()
    {
        if (!_gpHooked)
        {
            _gpHooked = true;
            Unloaded += (_, _) => StopGameLive();
        }
        _gpHost.Content = GamePingBody();
        if (_gpHost.Parent is ContentControl old) old.Content = null;
        var card = CardOf(_gpHost);
        card.Margin = new Thickness(0, 0, 0, 14);
        return card;
    }

    private void RefreshGamePing()
    {
        if (_tab == "games") _gpHost.Content = GamePingBody();
    }

    private StackPanel GamePingBody()
    {
        var game = GamePing.Find(_gpGame) ?? GamePing.Games[0];
        var body = new StackPanel();

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(Title("Ping por jogo", "Escolha o jogo e meça todos os servidores dele de uma vez. Só mede: não muda nada na sua rede."));
        var measure = Small(_gpRunning ? "Medindo..." : "Medir", true, MeasureGameAsync);
        measure.IsEnabled = !_gpRunning;
        measure.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(measure, 1);
        head.Children.Add(measure);
        body.Children.Add(head);

        body.Children.Add(Chips(GamePing.Games.Select(g => g.Name).ToList(), game.Name, name =>
        {
            if (_gpRunning) return;
            StopGameLive();
            _gpGame = GamePing.Games.First(g => g.Name == name).Id;
            RefreshGamePing();
        }));
        body.Children.Add(Muted(game.Exact ? GamePing.ExactNote : GamePing.ApproxNote, 11.5));

        if (_gpResultGame != game.Id || _gpResults.Count == 0)
        {
            if (_gpRunning) body.Children.Add(Muted("Medindo os servidores ao mesmo tempo...", 12));
            return body;
        }

        var best = GamePing.Best(_gpResults);
        var summary = new TextBlock { Text = GamePing.Summary(game, _gpResults), FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6),
            Foreground = best is null ? Brush("WarnBrush") : Brush("TextBrush") };
        body.Children.Add(summary);

        var header = GameGrid();
        string[] titles = { "Servidor", "Ping", "Variação", "Perda", "Nota", "" };
        for (int i = 0; i < titles.Length; i++)
        {
            var t = new TextBlock { Text = titles[i], FontSize = 11, Foreground = Brush("MutedBrush") };
            Grid.SetColumn(t, i);
            header.Children.Add(t);
        }
        body.Children.Add(header);
        foreach (var r in GamePing.Ranked(_gpResults)) body.Children.Add(GamePingRow(game, r, ReferenceEquals(r, best)));

        if (best is not null)
        {
            var liveRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            bool live = _gpLive is { IsCancellationRequested: false };
            var liveButton = Small(live ? "Parar" : "Acompanhar ao vivo", false, () =>
            {
                if (_gpLive is { IsCancellationRequested: false }) StopGameLive(); else _ = RunGameLiveAsync(best.Target);
                RefreshGamePing();
                return Task.CompletedTask;
            });
            liveButton.Margin = new Thickness(0);
            liveRow.Children.Add(liveButton);
            liveRow.Children.Add(new TextBlock { Text = $"Mede {best.Target.Name} uma vez por segundo enquanto você joga.", FontSize = 11.5, Foreground = Brush("MutedBrush"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            body.Children.Add(liveRow);
            if (live || _gpLiveValues.Count > 0)
            {
                body.Children.Add(Free(_gpChart));
                _gpLiveText.Foreground = Brush("MutedBrush");
                body.Children.Add(Free(_gpLiveText));
            }
        }
        return body;
    }

    private static Grid GameGrid()
    {
        var g = new Grid();
        foreach (var w in new GridLength[] { new(1, GridUnitType.Star), new(70), new(70), new(56), new(76), new(96) })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        return g;
    }

    private UIElement GamePingRow(PingGame game, PingResult r, bool best)
    {
        var g = GameGrid();
        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = r.Target.Name, FontSize = 13, FontWeight = best ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis });
        if (best) name.Children.Add(Pill("melhor", "#3A3000", "#FFC400"));
        if (!game.Exact) name.Children.Add(Pill("aproximado", "#26262C", "#C9C9D1"));
        g.Children.Add(name);

        int level = GameServers.Level(r.Median);
        var ping = new TextBlock { Text = r.Median is double m ? $"{m:0} ms" : "sem resposta", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = LevelBrush(level), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(ping, 1);
        g.Children.Add(ping);
        AddCell(g, 2, r.Jitter is double j ? $"{j:0} ms" : "—");
        AddCell(g, 3, $"{GamePing.LossPercent(r):0}%");
        var grade = GamePing.Grade(r);
        AddCell(g, 4, GamePing.GradeText(grade), grade switch { GameGrade.Otimo or GameGrade.Bom => "OkBrush", GameGrade.Regular => "WarnBrush", _ => "BadBrush" });

        var route = Small("Ver caminho", false, () => { OpenGameRoute(r.Target); return Task.CompletedTask; });
        route.Padding = new Thickness(8, 2, 8, 2);
        route.FontSize = 11.5;
        route.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(route, 5);
        g.Children.Add(route);

        return new Border { Child = g, Padding = new Thickness(2, 6, 2, 6), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Brush("Surface2Brush") };
    }

    /// <summary>Abre o rastreio de rota até o servidor: na aba Roteador e rota, ou em Ping e rotas quando a aba está dentro da Central de Rede.</summary>
    private void OpenGameRoute(PingTarget target)
    {
        _routeTarget = target;
        if (_only is { Length: > 0 } && !_only.Contains("route")) MainWindow.Current?.OpenRoute(target.Host);
        else SelectTab("route");
    }

    /// <summary>Só para o modo de fotos do CI: mede o jogo escolhido para a foto mostrar o resultado.</summary>
    internal Task MeasureGamePingForTourAsync() => MeasureGameAsync();

    private async Task MeasureGameAsync()
    {
        if (_gpRunning) return;
        var game = GamePing.Find(_gpGame) ?? GamePing.Games[0];
        StopGameLive();
        _gpRunning = true;
        _gpResults = Array.Empty<PingResult>();
        _gpResultGame = game.Id;
        RefreshGamePing();
        try
        {
            if (game.Exact && !_catalogLoaded) await LoadCatalogAsync();   // a lista da Valve vem da Steam
            var targets = GamePing.TargetsFor(game, _catalog, _userLat, _userLon);
            Say($"Medindo {targets.Count} servidor(es) de {game.Name}...", "MutedBrush");
            using var gate = new SemaphoreSlim(8);
            var results = await Task.WhenAll(targets.Select(async t =>
            {
                await gate.WaitAsync();
                try { return await NetMap.PingAsync(t, GamePing.Tries, CancellationToken.None); }
                finally { gate.Release(); }
            }));
            _gpResults = results;
            Say(GamePing.Summary(game, results), GamePing.Best(results) is null ? "WarnBrush" : "OkBrush");
        }
        finally
        {
            _gpRunning = false;
            RefreshGamePing();
        }
    }

    private void StopGameLive()
    {
        _gpLive?.Cancel();
        _gpLive = null;
    }

    private async Task RunGameLiveAsync(PingTarget target)
    {
        StopGameLive();
        var cts = new CancellationTokenSource();
        _gpLive = cts;
        _gpLiveValues.Clear();
        _gpChart.Values = null;
        var stats = new HopStats { Hop = 1 };
        var token = cts.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                double? ms = target.Icmp ? await NetAnalyzer.PingAsync(target.Host, 2000) : await NetAnalyzer.TcpPingAsync(target.Host, 443, 2000, token);
                if (token.IsCancellationRequested) break;
                stats.Add(ms);
                _gpLiveValues.Add(ms ?? 0);
                if (_gpLiveValues.Count > 60) _gpLiveValues.RemoveAt(0);
                _gpChart.Maximum = Math.Max(50, _gpLiveValues.Max() * 1.2);
                _gpChart.Values = _gpLiveValues.ToList();
                _gpLiveText.Text = $"{target.Name}: agora {(ms is double v ? $"{v:0} ms" : "sem resposta")} · média {stats.Average:0} ms · variação {stats.Jitter:0} ms · perda {stats.LossPercent:0.#}%";
                await Task.Delay(1000, token);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_gpLive, cts)) _gpLive = null;
        }
    }
}
