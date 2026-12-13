using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MBExtreme.Core.Games;
using MBExtreme.Core.Memory;
using MBExtreme.Core.Network;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Biblioteca de Jogos › Início: último jogo, jogados recentemente, Modo Jogo em um clique, atalhos de gravação, o PC agora e tutoriais.
/// Tudo vem do que o programa registrou (tempo jogado e FPS medido); o que nunca foi medido aparece como "sem medição".
/// </summary>
public sealed class GamesHomePage : ToolPageBase
{
    private readonly StackPanel _last = new();
    private readonly WrapPanel _recent = new();
    private readonly WrapPanel _modes = new();
    private readonly UniformGrid _now = new() { Columns = 4 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private double? _ping;
    private int _tick;

    public GamesHomePage() : base("Início", "Seu último jogo, os jogados recentemente e o Modo Jogo em um clique.")
    {
        Body.Children.Add(CardOf(_last));
        Body.Children.Add(Heading("Jogados recentemente"));
        Body.Children.Add(_recent);

        Body.Children.Add(Heading("Modo Jogo em um clique"));
        Body.Children.Add(Muted("Vale para todos os jogos da biblioteca: liga quando o jogo abre e desfaz quando ele fecha.", 11.5));
        Body.Children.Add(_modes);

        Body.Children.Add(Heading("Agora no PC"));
        Body.Children.Add(_now);

        Body.Children.Add(Heading("Atalhos"));
        var shortcuts = new WrapPanel();
        shortcuts.Children.Add(Shortcut("●  Gravar e transmitir", "record"));
        shortcuts.Children.Add(Shortcut("Medir o FPS", "gamefps"));
        shortcuts.Children.Add(Shortcut("Driver de vídeo", "drivers"));
        shortcuts.Children.Add(Shortcut("Editor de vídeos curtos", "shorts"));
        Body.Children.Add(shortcuts);

        Body.Children.Add(Heading("Tutoriais"));
        var help = SmallButton("▶  Ver os tutoriais de jogos no site", (_, _) => Tutorials.Open("hub-games"));
        help.HorizontalAlignment = HorizontalAlignment.Left;
        Body.Children.Add(help);

        _timer.Tick += async (_, _) => await RefreshNowAsync();
        Loaded += async (_, _) =>
        {
            BuildModes();
            await LoadGamesAsync();
            await RefreshNowAsync();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    private Button Shortcut(string text, string key)
    {
        var b = SmallButton(text, (_, _) => MainWindow.Current?.Go(key));
        b.Margin = new Thickness(0, 4, 8, 4);
        return b;
    }

    private async Task LoadGamesAsync()
    {
        _last.Children.Clear();
        _last.Children.Add(Muted("Procurando seus jogos...", 12));
        IReadOnlyList<GameHomeItem> recent;
        try
        {
            var games = await Task.Run(() => GameScanner.Scan(AppServices.GameLibrary));
            recent = await Task.Run(() => GameHome.Recent(games, AppServices.GameLibrary.Get, AppServices.Perf.Get, 5));
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            _last.Children.Clear();
            _last.Children.Add(Muted("Não foi possível ler os jogos agora: " + ex.Message, 12));
            return;
        }

        _last.Children.Clear();
        _recent.Children.Clear();
        if (recent.Count == 0)
        {
            _last.Children.Add(new TextBlock { Text = "Nenhum jogo aberto ainda", FontSize = 17, FontWeight = FontWeights.SemiBold });
            _last.Children.Add(Muted("Abra um jogo pela aba Meus jogos: o tempo jogado e o FPS aparecem aqui.", 12));
            var open = SmallButton("Abrir Meus jogos", (_, _) => MainWindow.Current?.Go("gamelibrary"), true);
            open.HorizontalAlignment = HorizontalAlignment.Left;
            open.Margin = new Thickness(0, 8, 0, 0);
            _last.Children.Add(open);
            _recent.Children.Add(Muted("Nada por aqui ainda.", 11.5));
            return;
        }

        var last = recent[0];
        _last.Children.Add(Muted("ÚLTIMO JOGO", 10.5));
        _last.Children.Add(new TextBlock { Text = last.Name, FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 8), TextWrapping = TextWrapping.Wrap });
        var stats = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 10) };
        stats.Children.Add(Stat("Tempo jogado", GameHome.Playtime(last.MinutesPlayed), last.LastPlayed is { } d ? "último: " + d.ToString("dd/MM") : ""));
        stats.Children.Add(Stat("FPS médio", last.LastAvgFps is { } fps ? $"{fps:0}" : "—",
            last.LastLow1Fps is { } low && low > 0 ? $"1% pior: {low:0}" : last.LastAvgFps is null ? "ainda sem medição" : ""));
        _last.Children.Add(stats);
        var buttons = new WrapPanel();
        var play = SmallButton("▶  Jogar com o Modo Jogo", (_, _) => OpenGame(last.Id, play: true), true);
        play.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(play);
        buttons.Children.Add(SmallButton("Abrir o jogo na biblioteca", (_, _) => OpenGame(last.Id, play: false)));
        _last.Children.Add(buttons);

        foreach (var item in recent)
        {
            var panel = new StackPanel { Width = 170 };
            panel.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(Muted(item.Line, 11.5));
            var card = new Button { Content = panel, Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(12, 8, 12, 8), HorizontalContentAlignment = HorizontalAlignment.Left };
            string id = item.Id;
            card.Click += (_, _) => OpenGame(id, play: false);
            _recent.Children.Add(card);
        }
    }

    private StackPanel Stat(string label, string value, string sub)
    {
        var p = new StackPanel();
        p.Children.Add(Muted(label, 11));
        p.Children.Add(new TextBlock { Text = value, FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Brush("AccentBrush") });
        if (sub.Length > 0) p.Children.Add(Muted(sub, 11));
        return p;
    }

    private static void OpenGame(string id, bool play)
    {
        GameLibraryPage.RequestOpen(id, play);
        MainWindow.Current?.Go("gamelibrary");
    }

    private void BuildModes()
    {
        _modes.Children.Clear();
        var settings = AppServices.Boost.Settings;
        var current = GameModePresets.Detect(settings);
        foreach (var preset in GameModePresets.All)
        {
            bool on = current?.Index == preset.Index;
            var panel = new StackPanel { Width = 200 };
            panel.Children.Add(new TextBlock { Text = (on ? "✓  " : "") + preset.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = on ? Brush("AccentBrush") : Brush("TextBrush") });
            panel.Children.Add(new TextBlock { Text = preset.Text, FontSize = 11.5, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            var b = new Button { Content = panel, Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(12, 10, 12, 10), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top };
            if (on) { b.BorderBrush = Brush("AccentBrush"); b.BorderThickness = new Thickness(2); }
            b.Click += (_, _) =>
            {
                GameModePresets.Apply(settings, preset);
                settings.Save();
                if (!settings.BoostAuto) AppServices.Boost.SetAuto(true);
                SetStatus($"Modo Jogo: {preset.Name}. Liga sozinho quando um jogo da lista abrir.", "OkBrush");
                BuildModes();
            };
            _modes.Children.Add(b);
        }
        if (current is null) _modes.Children.Add(Muted("Agora: personalizado (você mudou as opções na aba Modo Jogo).", 11));
    }

    private async Task RefreshNowAsync()
    {
        try
        {
            var sensors = await AppServices.Sensors;
            var s = await Task.Run(sensors.Read);
            var memory = MemoryService.GetStatus();
            if (_tick++ % 5 == 0) _ping = await NetworkMonitor.PingAsync();
            _now.Children.Clear();
            _now.Children.Add(Now("Vídeo", s.GpuTemperature is { } gt ? $"{gt:0}°" : "—", s.GpuLoad is { } gl ? $"uso {gl:0}%" : "sem sensor"));
            _now.Children.Add(Now("Processador", s.CpuTemperature is { } ct ? $"{ct:0}°" : "—", s.CpuLoad is { } cl ? $"uso {cl:0}%" : "sem sensor"));
            _now.Children.Add(Now("RAM livre", memory.TotalBytes > 0 ? $"{memory.AvailableBytes / 1024.0 / 1024 / 1024:0.0}" : "—", "GB"));
            _now.Children.Add(Now("Ping", _ping is { } p ? $"{p:0}" : "—", _ping is null ? "sem resposta" : "ms"));
        }
        catch (Exception ex) when (ex is InvalidOperationException or AggregateException)
        {
            _now.Children.Clear();
            _now.Children.Add(Muted("Não foi possível ler os sensores agora.", 11.5));
        }
    }

    private Border Now(string label, string value, string sub)
    {
        var p = new StackPanel();
        p.Children.Add(Muted(label, 11));
        p.Children.Add(new TextBlock { Text = value, FontSize = 20, FontWeight = FontWeights.Bold });
        p.Children.Add(Muted(sub, 11));
        var card = CardOf(p);
        card.Margin = new Thickness(0, 4, 8, 4);
        return card;
    }
}
