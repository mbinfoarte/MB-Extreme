using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.Core.Benchmark;
using MBExtreme.Core.Bottleneck;
using MBExtreme.Core.Fps;
using MBExtreme.Core.Games;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Desempenho: mede o jogo e, na mesma tela, mostra o FPS, o que segura o FPS e o que fazer. O jogo é achado sozinho.
/// Junta as antigas telas Medir FPS, Monitor de gargalos e Painel de FPS.
/// </summary>
public sealed class GameFpsPage : ToolPageBase
{
    private static readonly int[] Limits = { 60, 120, 300, 0 };
    private const int Warmup = 5;

    /// <summary>Uma medição na tela: feita aqui (com sensores) ou guardada sozinha ao abrir o jogo pela aba Meus jogos.</summary>
    private sealed record View(DateTime When, string Game, double Avg, double Low1, int Stutters, double? GpuTemp, IReadOnlyList<double> FrameMs,
        IReadOnlyDictionary<BottleneckKind, double>? Limits, string Primary, IReadOnlyList<string> Advice, FpsSession? Full);

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Button _start;
    private readonly TextBlock _game = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _hint;
    private readonly StackPanel _result = new();
    private readonly LiveChart _liveChart = new(300, Color.FromRgb(0xFF, 0xC4, 0x00)) { Height = 150, FormatMax = v => $"{v:0} ms" };
    private SensorRecorder _sensors = new();
    private int _limit = 120;
    private bool _capturing, _sampling, _stopping;
    private string? _target;
    private DateTime? _firstFrame;
    private DateTime _lastSensor;
    private string? _gpuName;

    public GameFpsPage() : base("Desempenho", "")
    {
        HideHeader();
        _hint = Muted("", 12.5);
        _start = SmallButton("Começar a medir", async (_, _) => { if (_capturing) await StopAsync(); else Start(); }, true);
        _start.FontSize = 16;
        _start.Margin = new Thickness(0, 0, 18, 0);
        _start.Padding = new Thickness(28, 12, 28, 12);

        var options = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var show = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = AppServices.Settings.OverlayOnGames, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        System.Windows.Automation.AutomationProperties.SetName(show, "Mostrar FPS no jogo");
        show.Click += (_, _) => SetOverlay(show.IsChecked == true);
        options.Children.Add(new TextBlock { Text = "Mostrar FPS no jogo", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("MutedBrush") });
        options.Children.Add(show);
        options.Children.Add(Menu(new[] { "Topo esquerdo", "Topo direito", "Base esquerda", "Base direita" }, "", AppServices.Overlay.Corner, i => AppServices.Overlay.Corner = i));
        options.Children.Add(Menu(new[] { "1 min", "2 min", "5 min", "quando eu clicar" }, "Parar em: ", Array.IndexOf(Limits, _limit), i => _limit = Limits[i]));

        var bar = new DockPanel();
        DockPanel.SetDock(options, Dock.Right);
        bar.Children.Add(options);
        DockPanel.SetDock(_start, Dock.Left);
        bar.Children.Add(_start);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(_game);
        names.Children.Add(_hint);
        bar.Children.Add(names);
        Body.Children.Add(CardOf(bar));
        Body.Children.Add(_result);

        _timer.Tick += async (_, _) => await TickAsync();
        Loaded += async (_, _) =>
        {
            AppServices.Boost.Changed -= OnBoost;
            AppServices.Boost.Changed += OnBoost;
            Idle();
            if (!_capturing) Show(All().FirstOrDefault());
            try { _gpuName = (await AppServices.Hardware()).Gpus.FirstOrDefault()?.Name; }
            catch (Exception ex) when (ex is InvalidOperationException or System.Management.ManagementException or AggregateException) { }
        };
        Unloaded += (_, _) => AppServices.Boost.Changed -= OnBoost;
    }

    private void OnBoost(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(Idle));

    /// <summary>Botão pequeno que abre uma lista de escolha única.</summary>
    private Button Menu(IReadOnlyList<string> items, string prefix, int selected, Action<int> pick)
    {
        var button = SmallButton(prefix + items[Math.Max(0, selected)] + "  ▾", (_, _) => { });
        button.Margin = new Thickness(0, 0, 8, 0);
        button.Padding = new Thickness(12, 6, 12, 6);
        int current = selected;
        button.Click += (_, _) =>
        {
            var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), PlacementTarget = button, Placement = PlacementMode.Bottom };
            for (int i = 0; i < items.Count; i++)
            {
                int index = i;
                var item = new MenuItem { Header = items[i], Style = (Style)FindResource("DarkMenuItem"), IsChecked = i == current };
                item.Click += (_, _) => { current = index; button.Content = prefix + items[index] + "  ▾"; pick(index); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        return button;
    }

    private void SetOverlay(bool on)
    {
        AppServices.Settings.OverlayOnGames = on;
        AppServices.Settings.Save();
        try
        {
            if (!on) AppServices.Overlay.HideOverlay();
            else if (_capturing || RunningGame() is not null) AppServices.Overlay.ShowOverlay();
            SetStatus(on ? "O FPS aparece por cima do jogo quando ele abrir. Se não aparecer, use o jogo sem bordas." : "");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { SetStatus("Não foi possível mostrar o FPS no jogo: " + ex.Message, "BadBrush"); }
    }

    // ------------------------------------------------------------ medir

    /// <summary>Processo do jogo aberto agora (o mesmo que o Modo Jogo vigia).</summary>
    private static string? RunningGame() => AppServices.Boost.ActiveGame is { Length: > 0 } g && g != "manual" ? g : null;

    private static string NiceName(string process) =>
        AppServices.GameLibrary.Found().FirstOrDefault(g => string.Equals(Path.GetFileNameWithoutExtension(g.ExeName), process, StringComparison.OrdinalIgnoreCase))?.Name ?? process;

    private void Idle()
    {
        if (_capturing) return;
        _start.Content = "Começar a medir";
        string? running = RunningGame();
        _game.Text = running is null ? "Abra o jogo" : NiceName(running);
        _hint.Text = running is null ? "Clique em Começar e jogue: o jogo é achado sozinho." : "Jogo encontrado. Clique em Começar e volte para ele.";
    }

    private void Start()
    {
        try
        {
            if (AppServices.GameMeasure.IsMeasuring) AppServices.GameMeasure.Stop();   // a medição automática dá lugar a esta
            _target = RunningGame();
            AppServices.Overlay.BeginCapture(_target);
            AppServices.Bottleneck.Start();
            if (AppServices.Settings.OverlayOnGames) AppServices.Overlay.ShowOverlay();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            SetStatus("Não foi possível medir (abra o MB Extreme como administrador): " + ex.Message, "BadBrush");
            return;
        }
        _sensors = new SensorRecorder();
        _capturing = true;
        _firstFrame = null;
        _lastSensor = DateTime.MinValue;
        _start.Content = "Parar";
        _game.Text = _target is null ? "Esperando o jogo..." : NiceName(_target);
        _hint.Text = "Jogue normalmente.";
        SetStatus("");
        _result.Children.Clear();
        var live = new StackPanel();
        live.Children.Add(Heading("Tempo de cada quadro"));
        live.Children.Add(_liveChart);
        _result.Children.Add(CardOf(live));
        _timer.Start();
    }

    private async Task TickAsync()
    {
        if (!_capturing || _stopping) return;
        // o jogo abriu depois de clicar em Começar: passa a medir só ele
        if (_target is null && RunningGame() is { } opened)
        {
            _target = opened;
            _firstFrame = null;
            _sensors = new SensorRecorder();
            AppServices.Overlay.BeginCapture(opened);
        }
        var live = AppServices.Overlay.CaptureLive(300);
        if (live is null) return;
        _firstFrame ??= DateTime.Now;
        double elapsed = (DateTime.Now - _firstFrame.Value).TotalSeconds;
        _game.Text = $"{NiceName(live.Name)} · {live.CurrentFps:0} FPS";
        _hint.Text = "Medindo há " + TimeSpan.FromSeconds(elapsed).ToString("mm\\:ss") + (_limit > 0 ? $". Para sozinho em {_limit / 60} min." : ".");
        _liveChart.Update(live.RecentFrameMs.ToList());
        if ((DateTime.Now - _lastSensor).TotalSeconds >= 1 && !_sampling && elapsed >= Warmup)
        {
            _lastSensor = DateTime.Now;
            _ = SampleAsync();
        }
        if (_limit > 0 && elapsed >= _limit + Warmup) await StopAsync();
    }

    private async Task SampleAsync()
    {
        _sampling = true;
        try
        {
            var sensors = await AppServices.Sensors;
            var snapshot = await Task.Run(sensors.Read);
            if (_capturing) _sensors.Add(snapshot);
        }
        catch (Exception ex) when (ex is InvalidOperationException or AggregateException) { }
        finally { _sampling = false; }
    }

    private async Task StopAsync()
    {
        if (!_capturing || _stopping) return;
        _stopping = true;
        _timer.Stop();
        try
        {
            var result = AppServices.Overlay.EndCapture();
            var report = await AppServices.Bottleneck.StopAsync(null);
            _capturing = false;
            Idle();
            var session = result is null ? null
                : await Task.Run(() => FpsSessionBuilder.Build(NiceName(result.Name), null, result.PresentSeconds, _sensors.Tracks(), Warmup, DateTime.Now, _gpuName));
            if (session is null)
            {
                Show(All().FirstOrDefault());
                SetStatus(result is null ? "Nenhum jogo mostrou imagem. Abra o jogo sem bordas e tente de novo." : "Foi pouco tempo. Jogue pelo menos 30 segundos.", "WarnBrush");
                return;
            }
            if (report is { Samples: >= 5 })
                session = session with
                {
                    Limits = report.Percent.ToDictionary(p => p.Key, p => Math.Round(p.Value, 1)), Primary = BottleneckAnalyzer.Label(report.Primary),
                    Advice = report.Advice.Where(a => !a.StartsWith("Isto é uma estimativa", StringComparison.Ordinal)).Take(2).ToArray(),
                };
            try { FpsSessionHistory.Add(session); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus("A medição não pôde ser guardada: " + ex.Message, "WarnBrush"); }
            Show(From(session));
            SetStatus("Medição pronta e guardada.", "OkBrush");
            if (RankingService.OptedIn)
            {
                var standing = await RankingService.SubmitGameAsync(session);
                SetStatus("Medição pronta e guardada. Ranking: " + RankingService.Describe(standing, session.Metrics.AverageFps), standing is null ? "WarnBrush" : "OkBrush");
            }
        }
        finally { _capturing = false; _stopping = false; Idle(); }
    }

    // ------------------------------------------------------------ resultado

    private static View From(FpsSession s) => new(s.When, s.Game, s.Metrics.AverageFps, s.Metrics.Low1Fps, s.Metrics.Stutters,
        s.Sensors.FirstOrDefault(t => t.Name == "Temperatura da GPU")?.Average, s.FrameMs, s.Limits, s.Primary ?? "", s.Advice ?? Array.Empty<string>(), s);

    /// <summary>As medições feitas aqui e as que o programa guardou sozinho, da mais nova para a mais antiga.</summary>
    private static IReadOnlyList<View> All()
    {
        var names = AppServices.GameLibrary.Found().ToDictionary(g => g.Id, g => g.Name);
        var auto = AppServices.Perf.All().Where(p => names.ContainsKey(p.Key)).SelectMany(p => p.Value.Where(s => s.AvgFps > 0).Select(s =>
            new View(s.StartedAt, names[p.Key], s.AvgFps, s.Low1Fps, s.Stutters, null, s.FrameMs, null, s.Bottleneck, s.Advice.Length > 0 ? new[] { s.Advice } : Array.Empty<string>(), null)));
        return FpsSessionHistory.Load().Select(From).Concat(auto).OrderByDescending(v => v.When).ToList();
    }

    private Border Stat(string title, string value)
    {
        var stack = new StackPanel();
        stack.Children.Add(Muted(title));
        stack.Children.Add(new TextBlock { Text = value, FontSize = 28, FontWeight = FontWeights.Bold, Foreground = Brush("AccentBrush") });
        var card = CardOf(stack);
        card.Margin = new Thickness(0, 0, 10, 10);
        return card;
    }

    private Grid TwoColumns(UIElement left, UIElement right)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var a = CardOf(left);
        a.Margin = new Thickness(0, 0, 10, 10);
        var b = CardOf(right);
        b.Margin = new Thickness(0, 0, 10, 10);
        Grid.SetColumn(b, 1);
        grid.Children.Add(a);
        grid.Children.Add(b);
        return grid;
    }

    private void Show(View? v)
    {
        _result.Children.Clear();
        if (v is null)
        {
            _result.Children.Add(CardOf(Muted("O FPS médio, as travadas e o que segura o seu jogo aparecem aqui depois da primeira medição.", 13)));
            return;
        }
        var all = All();
        var head = Heading($"{v.Game} · {When(v.When)}");
        if (all.FirstOrDefault(x => x.Game == v.Game && x.When < v.When) is { } before)
        {
            double diff = v.Avg - before.Avg;
            head.Text += Math.Abs(diff) < 1 ? " · igual à anterior" : $" · {diff:+0;-0} FPS que a anterior";
        }
        _result.Children.Add(head);
        _result.Children.Add(TileGrid(new[]
        {
            Stat("FPS médio", $"{v.Avg:0}"), Stat("1% pior", v.Low1 > 0 ? $"{v.Low1:0}" : "—"), Stat("Travadas", v.Stutters.ToString()),
            Stat("Temperatura do vídeo", v.GpuTemp is { } t ? $"{t:0} °C" : "—"),
        }, 4, 180));

        var chart = new StackPanel();
        chart.Children.Add(Heading("Tempo de cada quadro"));
        chart.Children.Add(Muted("Linha reta é jogo liso. Pico é travada."));
        if (v.FrameMs.Count >= 2)
        {
            var line = new LiveChart(Math.Max(10, v.FrameMs.Count), Color.FromRgb(0xFF, 0xC4, 0x00)) { Height = 170, Margin = new Thickness(0, 8, 0, 0), FormatMax = x => $"{x:0.#} ms" };
            line.Loaded += (_, _) => line.Update(v.FrameMs.ToList());
            chart.Children.Add(line);
        }
        else chart.Children.Add(Muted("Sem os quadros desta medição."));

        var holds = new StackPanel();
        holds.Children.Add(Heading("O que segura o seu FPS"));
        if (v.Limits is { } limits)
        {
            foreach (var (kind, name, color) in new[]
            {
                (BottleneckKind.Gpu, "Placa de vídeo", "#FFC400"), (BottleneckKind.Cpu, "Processador", "#6CB6FF"), (BottleneckKind.Memory, "Memória", "#C084FC"),
                (BottleneckKind.Disk, "Disco", "#3DDC97"), (BottleneckKind.Thermal, "Calor", "#FF5A5F"), (BottleneckKind.Balanced, "Nada segurando", "#8A8A94"),
            })
            {
                double pct = limits.TryGetValue(kind, out double p) ? p : 0;
                if (kind == BottleneckKind.Balanced && pct < 1) continue;
                var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
                row.Children.Add(new TextBlock { Text = name, Width = 118, FontSize = 13 });
                var value = new TextBlock { Text = $"{pct:0}%", Width = 44, TextAlignment = TextAlignment.Right, FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(value, Dock.Right);
                row.Children.Add(value);
                row.Children.Add(new ProgressBar { Maximum = 100, Value = pct, Height = 8, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)new BrushConverter().ConvertFromString(color)! });
                holds.Children.Add(row);
            }
        }
        else holds.Children.Add(new TextBlock { Text = v.Primary.Length > 0 ? v.Primary : "Sem leitura nesta medição.", FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        _result.Children.Add(TwoColumns(chart, holds));

        var todo = new StackPanel();
        todo.Children.Add(Heading("O que fazer"));
        foreach (string line in v.Advice.DefaultIfEmpty("Jogue mais tempo para eu achar o que segura o seu FPS."))
            todo.Children.Add(new TextBlock { Text = line, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var actions = new WrapPanel();
        var tune = SmallButton("Aplicar ajustes para jogos", (_, _) => MainWindow.Current?.Go("tweaks-game"), true);
        tune.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(tune);
        if (v.Full is { } full) { var save = SmallButton("Salvar relatório", (_, _) => SaveHtml(full)); save.Margin = new Thickness(0); actions.Children.Add(save); }
        todo.Children.Add(actions);

        var saved = new StackPanel();
        saved.Children.Add(Heading("Medições guardadas"));
        foreach (var item in all.Take(8))
        {
            var it = item;
            var row = new DockPanel();
            var fps = new TextBlock { Text = $"{it.Avg:0} FPS", FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(fps, Dock.Right);
            row.Children.Add(fps);
            row.Children.Add(new TextBlock { Text = $"{it.Game} · {When(it.When)}", TextTrimming = TextTrimming.CharacterEllipsis });
            var b = new Button
            {
                Content = row, Style = (Style)FindResource("GhostButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 5), FontSize = 12.5,
            };
            if (it.When == v.When) b.BorderBrush = Brush("AccentBrush");
            b.Click += (_, _) => Show(it);
            if (it.Full is not null)
            {
                var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu") };
                var remove = new MenuItem { Header = "Apagar esta medição", Style = (Style)FindResource("DarkMenuItem") };
                remove.Click += (_, _) => { FpsSessionHistory.Remove(it.When); Show(All().FirstOrDefault()); };
                menu.Items.Add(remove);
                b.ContextMenu = menu;
            }
            saved.Children.Add(b);
        }
        _result.Children.Add(TwoColumns(todo, saved));
    }

    private static string When(DateTime d) => d.Date == DateTime.Today ? $"Hoje {d:HH:mm}" : d.Date == DateTime.Today.AddDays(-1) ? $"Ontem {d:HH:mm}" : d.ToString("dd/MM HH:mm");

    private void SaveHtml(FpsSession s)
    {
        string name = new(s.Game.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').Take(30).ToArray());
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Página (*.html)|*.html", FileName = $"fps-{name}-{s.When:yyyyMMdd-HHmm}.html", Title = "Salvar o relatório" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, SessionReport.ToHtml(s), new System.Text.UTF8Encoding(false));
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
            SetStatus("Relatório salvo.", "OkBrush");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { SetStatus("Não foi possível salvar: " + ex.Message, "BadBrush"); }
    }
}
