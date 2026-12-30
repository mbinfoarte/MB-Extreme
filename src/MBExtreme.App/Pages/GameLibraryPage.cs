using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MBExtreme.Core.Games;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Meus jogos: todos os jogos achados no PC, de qualquer loja, em capas grandes. O raio amarelo diz que o jogo já está preparado.
/// Clicar numa capa abre o painel do lado, só com Jogar e a escolha da janela; o resto entra sozinho com o jogo.
/// </summary>
public sealed class GameLibraryPage : ToolPageBase
{
    private const double CardWidth = 172, CardHeight = 232;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly GameWindowMode[] WindowModes = { GameWindowMode.TelaCheia, GameWindowMode.SemBordas, GameWindowMode.Janela };
    private readonly TextBlock _count;
    private readonly TextBox _search;
    private readonly Button _again;
    private readonly StackPanel _doubts = new() { Margin = new Thickness(0, 0, 0, 6) };
    private readonly WrapPanel _grid = new();
    private readonly StackPanel _side = new();
    private readonly Border _sideCard;
    private readonly Grid _split = new();
    private readonly StackPanel _scanView = new() { MaxWidth = 620, Margin = new Thickness(0, 20, 0, 0) };
    private readonly Dictionary<string, Border> _cards = new();
    private readonly Dictionary<string, ImageSource> _covers = new();
    private IReadOnlyList<InstalledGame> _games = Array.Empty<InstalledGame>();
    private InstalledGame? _selected;
    private bool _busy;
    private readonly DockPanel _top;
    private readonly ContentControl _dlss = new() { Visibility = Visibility.Collapsed };

    public GameLibraryPage() : base("Meus jogos", "")
    {
        HideHeader();
        _count = Muted("", 12.5);
        var top = _top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var (searchBox, search) = Controls.CompactPick.Search("Buscar jogo...", 220);
        _search = search;
        _search.TextChanged += (_, _) => RenderGrid();
        _again = SmallButton("Procurar de novo", async (_, _) => await ScanAsync());
        _again.Margin = new Thickness(10, 0, 0, 0);
        right.Children.Add(searchBox);
        right.Children.Add(_again);
        DockPanel.SetDock(right, Dock.Right);
        top.Children.Add(right);
        var title = new StackPanel();
        title.Children.Add(new TextBlock { Text = "Meus jogos", FontSize = 22, FontWeight = FontWeights.SemiBold });
        title.Children.Add(_count);
        top.Children.Add(title);
        Body.Children.Add(top);
        Body.Children.Add(_scanView);

        _split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _split.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel();
        left.Children.Add(_doubts);
        left.Children.Add(_grid);
        _split.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = left });
        _sideCard = CardOf(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _side });
        _sideCard.Width = 330;
        _sideCard.Margin = new Thickness(16, 0, 0, 0);
        _sideCard.Visibility = Visibility.Collapsed;
        Grid.SetColumn(_sideCard, 1);
        _split.Children.Add(_sideCard);
        Body.Children.Add(_split);
        Body.Children.Add(_dlss);

        SizeChanged += (_, _) => _split.Height = Math.Max(380, ActualHeight - 150);
        Unloaded += (_, _) =>
        {
            AppServices.Games.Changed -= OnChanged;
            AppServices.Games.GameChanged -= OnGameChanged;
            AppServices.Games.StepChanged -= RenderScan;
        };
        Loaded += async (_, _) =>
        {
            AppServices.Games.Changed -= OnChanged;
            AppServices.Games.GameChanged -= OnGameChanged;
            AppServices.Games.StepChanged -= RenderScan;
            AppServices.Games.Changed += OnChanged;
            AppServices.Games.GameChanged += OnGameChanged;
            AppServices.Games.StepChanged += RenderScan;
            Refresh();
            _ = ReadPcAsync();
            if (AppServices.GameLibrary.ScannedAt is null) await ScanAsync();   // primeira vez: procura sem a pessoa pedir
        };
    }

    /// <summary>Os conselhos do jogo dependem da placa: lê o PC uma vez e completa o painel.</summary>
    private async Task ReadPcAsync()
    {
        await AppServices.Games.ReadHardwareAsync();
        if (IsLoaded && _selected is not null) RenderSide();
    }

    // ------------------------------------------------------------ procura

    private async Task ScanAsync()
    {
        if (_busy) return;
        _busy = true;
        _again.IsEnabled = false;
        SetStatus("");
        try
        {
            var task = AppServices.Games.ScanAsync(full: true);
            RenderScan();
            await task;
            if (AppServices.Games.LastError is { } error) SetStatus("Não deu para procurar tudo: " + error, "BadBrush");
        }
        finally
        {
            _busy = false;
            _again.IsEnabled = true;
            Refresh();
        }
    }

    /// <summary>"Onde estou procurando": só aparece enquanto a procura pedida nesta tela roda.</summary>
    private void RenderScan()
    {
        bool show = _busy && AppServices.Games.Scanning;
        _scanView.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        bool dlss = _dlss.Visibility == Visibility.Visible;
        _split.Visibility = show || dlss ? Visibility.Collapsed : Visibility.Visible;
        if (!show) return;
        _scanView.Children.Clear();
        int step = AppServices.Games.StepIndex, found = AppServices.Games.StepFound;
        _scanView.Children.Add(new TextBlock { Text = "Procurando seus jogos...", FontSize = 20, FontWeight = FontWeights.SemiBold });
        _scanView.Children.Add(Muted(found == 1 ? "1 jogo até agora" : $"{found} jogos até agora", 13));
        _scanView.Children.Add(new ProgressBar { Style = (Style)FindResource("GradientProgress"), Minimum = 0, Maximum = GameScanner.Steps.Count, Value = step + 0.5, Margin = new Thickness(0, 12, 0, 12) });
        for (int i = 0; i < GameScanner.Steps.Count; i++)
            _scanView.Children.Add(new TextBlock
            {
                Text = (i < step ? "✓   " : i == step ? "●   " : "○   ") + GameScanner.Steps[i], FontSize = 13.5, Margin = new Thickness(0, 5, 0, 5),
                Foreground = Brush(i < step ? "OkBrush" : i == step ? "AccentBrush" : "MutedBrush"),
            });
    }

    private void OnChanged() { if (!_busy) Refresh(); }

    private void OnGameChanged(string id)
    {
        if (_games.FirstOrDefault(g => g.Id == id) is not { } game) return;
        _covers.Remove(id);
        if (_cards.TryGetValue(id, out var old) && _grid.Children.IndexOf(old) is >= 0 and var at)
        {
            _grid.Children.RemoveAt(at);
            _grid.Children.Insert(at, _cards[id] = BuildCard(game));
        }
        if (_selected?.Id == id) RenderSide();
    }

    private void Refresh()
    {
        RenderScan();
        _games = AppServices.GameLibrary.Found().OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        _count.Text = _games.Count == 0
            ? "Nenhum jogo encontrado ainda."
            : (_games.Count == 1 ? "1 jogo encontrado." : $"{_games.Count} jogos encontrados.") + " Raio amarelo: já otimizado."
                + (_games.Any(g => Dlss5.Find(g.Name, g.ExeName) is not null) ? " Selo verde: aceita DLSS 5." : "");
        _selected = _selected is null ? null : _games.FirstOrDefault(g => g.Id == _selected.Id);
        RenderDoubts();
        RenderGrid();
        RenderSide();
    }

    /// <summary>"É jogo?": perguntado uma vez e lembrado.</summary>
    private void RenderDoubts()
    {
        _doubts.Children.Clear();
        var doubts = AppServices.GameLibrary.Doubts().OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (doubts.Count == 0) return;
        _doubts.Children.Add(Heading(doubts.Count == 1 ? "Fiquei em dúvida neste" : $"Fiquei em dúvida nestes {doubts.Count}"));
        foreach (var d in doubts)
        {
            var g = d;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var yes = SmallButton("É jogo", async (_, _) => await AppServices.Games.AnswerAsync(g, true), true);
            var no = SmallButton("Não é", async (_, _) => await AppServices.Games.AnswerAsync(g, false));
            no.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(yes);
            buttons.Children.Add(no);
            _doubts.Children.Add(Row(g.Name, g.InstallPath, buttons));
        }
    }

    // ------------------------------------------------------------ capas

    private void RenderGrid()
    {
        _grid.Children.Clear();
        _cards.Clear();
        string query = _search.Text.Trim();
        foreach (var game in _games)
        {
            if (query.Length > 0 && !GameDiscovery.Normalize(game.Name).Contains(GameDiscovery.Normalize(query), StringComparison.Ordinal)) continue;
            _grid.Children.Add(_cards[game.Id] = BuildCard(game));
        }
        if (query.Length == 0) _grid.Children.Add(AddCard());
    }

    private static readonly Brush DlssGreen = new SolidColorBrush(Color.FromRgb(0x8F, 0xE3, 0x5A));

    private Border BuildCard(InstalledGame game)
    {
        var root = new Grid { Clip = new RectangleGeometry(new Rect(0, 0, CardWidth - 2, CardHeight - 2), 11, 11) };
        var cover = new Border();
        var icon = new Image { Width = 64, Height = 64, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        root.Children.Add(icon);
        root.Children.Add(cover);
        root.Children.Add(new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(10, 26, 10, 9),
            Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(235, 0, 0, 0), 90),
            Child = new TextBlock { Text = game.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.White },
        });
        var pills = new StackPanel { Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        root.Children.Add(pills);
        pills.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0)), CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2, 8, 2),
            HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = CardWidth - 56,
            Child = new TextBlock { Text = game.LauncherName, FontSize = 10, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
        });
        if (Dlss5.Find(game.Name, game.ExeName) is not null)
            pills.Children.Add(new Border
            {
                Background = DlssGreen, CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                ToolTip = "Este jogo aceita DLSS 5", Child = new TextBlock { Text = "DLSS 5", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.Black },
            });
        if (GameAutoPlan.Ready(AppServices.GameLibrary.Get(game.Id)))
            root.Children.Add(new Border
            {
                Background = Brush("AccentBrush"), CornerRadius = new CornerRadius(14), Width = 28, Height = 28, Margin = new Thickness(7),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Já otimizado: é só jogar",
                Child = new TextBlock
                {
                    Text = "\uE945", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = Brushes.Black,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            });
        bool on = _selected?.Id == game.Id;
        var card = new Border
        {
            Width = CardWidth, Height = CardHeight, Margin = new Thickness(0, 0, 12, 12), CornerRadius = new CornerRadius(12), Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brush("Surface2Brush"), BorderBrush = Brush(on ? "AccentBrush" : "BorderBrush"), BorderThickness = new Thickness(on ? 2 : 1), Child = root, ToolTip = game.Name,
            Focusable = true,
        };
        System.Windows.Automation.AutomationProperties.SetName(card, game.Name);
        card.MouseLeftButtonUp += (_, _) => Select(game);
        card.KeyDown += (_, e) => { if (e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) { Select(game); e.Handled = true; } };
        _ = LoadCoverAsync(game, cover, icon);
        return card;
    }

    private Border AddCard()
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = "+", FontSize = 34, FontWeight = FontWeights.Bold, Foreground = Brush("AccentBrush"), HorizontalAlignment = HorizontalAlignment.Center });
        text.Children.Add(new TextBlock { Text = "Adicionar jogo", FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        var hint = Muted("se faltar algum");
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        text.Children.Add(hint);
        var button = new Button
        {
            Content = text, Style = (Style)FindResource("GhostButton"), Width = CardWidth, Height = CardHeight, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(6),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, "Adicionar jogo");
        button.Click += async (_, _) => await AddManualAsync();
        return new Border { Child = button };
    }

    private async Task LoadCoverAsync(InstalledGame game, Border cover, Image icon)
    {
        if (!_covers.TryGetValue(game.Id, out var picture))
        {
            string? file = await AppServices.Games.CoverAsync(game, search: false);
            picture = file is null ? null : await Task.Run(() => LoadBitmap(file));
            if (picture is not null) _covers[game.Id] = picture;
        }
        if (picture is not null) { cover.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill }; return; }
        icon.Source = await Task.Run(() => ExtractIcon(game));
    }

    private static BitmapSource? LoadBitmap(string file)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;   // capa trocada no mesmo arquivo aparece na hora
            bitmap.DecodePixelWidth = 360;
            bitmap.UriSource = new Uri(file);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException) { return null; }
    }

    private static BitmapSource? ExtractIcon(InstalledGame game)
    {
        try
        {
            string? exe = IsExe(game.LaunchTarget) ? game.LaunchTarget : GameFiles.FindExePath(game);
            if (exe is null || !File.Exists(exe)) return null;
            using var ico = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            if (ico is null) return null;
            var source = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception) { return null; }
    }

    private static bool IsExe(string? target) => target is not null && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(target);

    // ------------------------------------------------------------ painel do lado

    private void Select(InstalledGame game)
    {
        _selected = game;
        foreach (var (id, card) in _cards)
        {
            card.BorderBrush = Brush(id == game.Id ? "AccentBrush" : "BorderBrush");
            card.BorderThickness = new Thickness(id == game.Id ? 2 : 1);
        }
        RenderSide();
    }

    private void RenderSide()
    {
        _sideCard.Visibility = _selected is null ? Visibility.Collapsed : Visibility.Visible;
        _side.Children.Clear();
        if (_selected is not { } game) return;
        var s = AppServices.GameLibrary.Get(game.Id);
        bool ready = GameAutoPlan.Ready(s);

        var head = new DockPanel();
        var cover = new Border { Width = 92, Height = 124, CornerRadius = new CornerRadius(10), Background = Brush("Surface2Brush"), Margin = new Thickness(0, 0, 14, 0) };
        var icon = new Image { Width = 48, Height = 48 };
        cover.Child = icon;
        _ = LoadCoverAsync(game, cover, icon);
        head.Children.Add(cover);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = game.Name, FontSize = 18, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        names.Children.Add(Muted(game.LauncherName + (s.MinutesPlayed >= 1 ? $" · {GameHome.Playtime(s.MinutesPlayed)} jogadas" : ""), 12));
        names.Children.Add(new TextBlock
        {
            Text = ready ? "✓ Pronto para jogar" : s.NoAuto ? "Sem otimização" : game.ExeName is null ? "Abra uma vez para otimizar" : "Preparando...", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap, Foreground = Brush(ready ? "OkBrush" : "MutedBrush"),
        });
        head.Children.Add(names);
        _side.Children.Add(head);

        var play = SmallButton("▶   Jogar", (_, _) => Play(game), true);
        play.FontSize = 18;
        play.Padding = new Thickness(10, 13, 10, 13);
        play.Margin = new Thickness(0, 16, 0, 6);
        play.HorizontalAlignment = HorizontalAlignment.Stretch;
        _side.Children.Add(play);

        _side.Children.Add(Heading("Como abrir"));
        var modes = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var mode in WindowModes) modes.Children.Add(ModeButton(game, mode, s.WindowMode == mode));
        _side.Children.Add(modes);
        if (WindowNote(game, s.WindowMode) is { } note)
        {
            var warn = Muted(note);
            warn.Foreground = Brush("WarnBrush");
            warn.Margin = new Thickness(0, 6, 0, 0);
            _side.Children.Add(warn);
        }

        if (Dlss5.Find(game.Name, game.ExeName) is { } dlss && AppServices.Games.Gpu is { } gpu) _side.Children.Add(DlssBox(game, dlss, gpu));
        if (AppServices.Games.PlanFor(game) is { InGame.Count: > 0 } plan) _side.Children.Add(InGameBox(plan));
        if (ready)
        {
            var line = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = Brush("MutedBrush") };
            line.Inlines.Add(new System.Windows.Documents.Run("✓  ") { Foreground = Brush("OkBrush") });
            line.Inlines.Add(new System.Windows.Documents.Run(ReadyLine(game.Id, s)));
            _side.Children.Add(line);
        }

        var foot = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        foot.Children.Add(SmallButton("Trocar capa", async (_, _) => await PickCoverAsync(game)));
        var undo = ready
            ? SmallButton("Desfazer", async (_, _) => await UndoAsync(game))
            : s.NoAuto && game.ExeName is not null ? SmallButton("Otimizar", async (_, _) => await PrepareAsync(game), true) : null;
        if (undo is not null) { undo.Margin = new Thickness(8, 0, 0, 0); foot.Children.Add(undo); }
        var remove = SmallButton("Não é jogo", async (_, _) => await AppServices.Games.AnswerAsync(game, false));
        remove.Margin = new Thickness(8, 0, 0, 0);
        foot.Children.Add(remove);
        _side.Children.Add(foot);
    }

    /// <summary>Só o que vale de verdade para este jogo neste PC (nada de prometer o que não foi ligado).</summary>
    private static string ReadyLine(string id, GameSettings s)
    {
        var parts = new List<string>();
        if (AppServices.Settings.BoostSwitchPlan && s.PlanTweaks.Any(GameAutoPlan.IsEnergy)) parts.Add("energia");
        if (AppServices.GameDriver.HasBackup(id)) parts.Add("placa de vídeo");
        parts.Add("prioridade");
        string all = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " e " + parts[^1];
        return char.ToUpper(all[0]) + all[1..] + (parts.Count == 1 ? " entra sozinha ao jogar." : " entram sozinhas ao jogar.");
    }

    private static Border Box(UIElement child, Brush edge, Brush background) => new()
    {
        Background = background, BorderBrush = edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 14, 12),
        Margin = new Thickness(0, 14, 0, 0), Child = child,
    };

    /// <summary>"Mude dentro do jogo": o que escolher no menu do jogo para este PC, uma linha por ajuste, e a dica do jogo.</summary>
    private Border InGameBox(GameTitlePlan plan)
    {
        var st = new StackPanel();
        st.Children.Add(new TextBlock { Text = "Mude dentro do jogo", FontSize = 14.5, FontWeight = FontWeights.SemiBold });
        st.Children.Add(Muted("Melhor para o seu PC: " + plan.TierName.Replace("PC ", "").Replace("de entrada/", "")));
        var edge = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xC4, 0x00));
        void Add(UIElement row) => st.Children.Add(new Border { BorderBrush = edge, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 8, 0, 8), Child = row });
        ((TextBlock)st.Children[1]).Margin = new Thickness(0, 1, 0, 8);
        foreach (var (name, value) in GameTitles.Rows(plan.InGame))
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = name, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) });
            var v = new TextBlock { Text = value, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brush("AccentBrush"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, MaxWidth = 165 };
            Grid.SetColumn(v, 1);
            row.Children.Add(v);
            Add(row);
        }
        if (plan.Title.Tips.FirstOrDefault() is { } tip) Add(Muted(tip, 12.5));
        foreach (string warning in plan.Title.Warnings) { var w = Muted(warning, 12.5); w.Foreground = Brush("WarnBrush"); Add(w); }
        return Box(st, new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xC4, 0x00)), new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xC4, 0x00)));
    }

    /// <summary>Caixa do DLSS 5: se a placa e o driver deste PC aceitam e o que fazer.</summary>
    private Border DlssBox(InstalledGame game, Dlss5Game dlss, MBExtreme.Core.Hardware.GpuSummary gpu)
    {
        var state = Dlss5.StateFor(dlss, gpu.Name, gpu.DriverVersion);
        var (status, text, action) = Dlss5.Texts(state);
        string color = state switch { Dlss5State.Ready => "OkBrush", Dlss5State.OldDriver => "WarnBrush", _ => "MutedBrush" };
        var st = new StackPanel();
        var head = new DockPanel();
        var right = new TextBlock { Text = status, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Brush(color), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(right, Dock.Right);
        head.Children.Add(right);
        head.Children.Add(new TextBlock { Text = "DLSS 5", FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = DlssGreen });
        st.Children.Add(head);
        var about = Muted(text, 12.5);
        about.Margin = new Thickness(0, 5, 0, 10);
        st.Children.Add(about);
        var button = SmallButton(action, (_, _) =>
        {
            if (state == Dlss5State.Ready) OpenDlss(game, gpu.Name);
            else MainWindow.Current?.Go(state == Dlss5State.OldDriver ? "drivers" : "hardware");
        }, state is Dlss5State.Ready or Dlss5State.OldDriver);
        button.Margin = new Thickness(0);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        st.Children.Add(button);
        return Box(st, Brush(state is Dlss5State.Ready or Dlss5State.OldDriver ? color : "BorderBrush"), Brush("Surface2Brush"));
    }

    private void OpenDlss(InstalledGame game, string gpu)
    {
        void Close()
        {
            _dlss.Content = null;
            _dlss.Visibility = Visibility.Collapsed;
            _top.Visibility = Visibility.Visible;
            RenderScan();
        }
        _dlss.Content = new GameDlss5View(game, gpu, Close, () => Play(game));
        _dlss.Visibility = Visibility.Visible;
        _top.Visibility = Visibility.Collapsed;
        RenderScan();
    }

    private Button ModeButton(InstalledGame game, GameWindowMode mode, bool on)
    {
        var line = Brush(on ? "AccentBrush" : "MutedBrush");
        var screen = new Grid { Width = 38, Height = 25, HorizontalAlignment = HorizontalAlignment.Center };
        screen.Children.Add(new Border { BorderBrush = line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3) });
        screen.Children.Add(new Border { Background = line, CornerRadius = new CornerRadius(1), Margin = new Thickness(mode switch { GameWindowMode.TelaCheia => 0, GameWindowMode.SemBordas => 4, _ => 9 }, mode switch { GameWindowMode.TelaCheia => 0, GameWindowMode.SemBordas => 4, _ => 7 }, mode switch { GameWindowMode.TelaCheia => 0, GameWindowMode.SemBordas => 4, _ => 9 }, mode switch { GameWindowMode.TelaCheia => 0, GameWindowMode.SemBordas => 4, _ => 5 }) });
        var text = new StackPanel();
        text.Children.Add(screen);
        string name = mode switch { GameWindowMode.TelaCheia => "Tela cheia", GameWindowMode.SemBordas => "Sem bordas", _ => "Janela" };
        text.Children.Add(new TextBlock { Text = name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
        var button = new Button
        {
            Content = text, Style = (Style)FindResource("GhostButton"), Padding = new Thickness(2, 10, 2, 8), Margin = new Thickness(0, 0, 6, 0),
            BorderThickness = new Thickness(on ? 2 : 1),
        };
        if (on) button.BorderBrush = Brush("AccentBrush");
        System.Windows.Automation.AutomationProperties.SetName(button, name + (on ? " (escolhido)" : ""));
        // clicar no escolhido volta ao jeito que o jogo guardou
        button.Click += async (_, _) => await SetWindowModeAsync(game, on ? GameWindowMode.Padrao : mode);
        return button;
    }

    private readonly Dictionary<string, GameEngine> _engines = new();

    /// <summary>Quando o jogo não aceita escolher a janela por fora, diz onde mudar. Null = vai funcionar (ou ainda não foi escolhido).</summary>
    private string? WindowNote(InstalledGame game, GameWindowMode mode)
    {
        if (mode == GameWindowMode.Padrao || !_engines.TryGetValue(game.Id, out var engine)) return null;
        if (engine == GameEngine.Unreal && mode == GameWindowMode.SemBordas) return null;   // gravado no arquivo de configuração do jogo
        bool passes = game.Launcher is GameLauncher.Steam or GameLauncher.Gog or GameLauncher.Pc || (game.Launcher is GameLauncher.Manual && IsExe(game.LaunchTarget));
        return passes && GameWindow.LaunchArgs(engine, mode) is not null ? null : "Este jogo só aceita mudar a janela no menu de vídeo dele.";
    }

    private async Task SetWindowModeAsync(InstalledGame game, GameWindowMode mode)
    {
        var engine = _engines[game.Id] = await Task.Run(() => GameWindow.DetectEngine(game.InstallPath));
        try
        {
            AppServices.GameLibrary.Update(game.Id, s =>
            {
                s.WindowMode = mode;
                if (engine != GameEngine.Unreal) return;
                if (mode == GameWindowMode.Padrao) GameWindowService.RestoreUnreal(s);
                else GameWindowService.ApplyUnreal(game, mode, s);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus("Não foi possível gravar: " + ex.Message, "BadBrush"); }
        if (_selected?.Id == game.Id) RenderSide();
    }

    // ------------------------------------------------------------ ações

    private async Task UndoAsync(InstalledGame game)
    {
        SetStatus($"Desfazendo {game.Name}...");
        var failed = await AppServices.Games.UndoAsync(game);
        SetStatus(failed.Count == 0 ? $"{game.Name} voltou ao que era." : "Parte não voltou: " + failed[0], failed.Count == 0 ? "OkBrush" : "BadBrush");
    }

    private async Task PrepareAsync(InstalledGame game)
    {
        SetStatus($"Preparando {game.Name}...");
        await AppServices.Games.PrepareAsync(game);
        SetStatus($"{game.Name} pronto para jogar.", "OkBrush");
    }

    private async Task AddManualAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Jogo (*.exe)|*.exe", Title = "Escolha o jogo" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        _search.Text = "";
        await AppServices.Games.AddAsync(dialog.FileName);
        if (_games.FirstOrDefault(g => string.Equals(g.LaunchTarget, dialog.FileName, StringComparison.OrdinalIgnoreCase)) is { } added) Select(added);
    }

    private async Task PickCoverAsync(InstalledGame game)
    {
        string folder = GameCenter.CoverFolder;
        var picker = new CoverPickerWindow(Http, game.Name, AppServices.Settings, CoverSearch.FindCustom(folder, game.Id) is not null) { Owner = Window.GetWindow(this) };
        if (picker.ShowDialog() != true) return;
        string? error = null;
        if (picker.RemoveCustom) CoverSearch.RemoveCustom(folder, game.Id);
        else if (picker.ChosenFile is { } local) error = WebCoverSearch.SaveFromFile(local, folder, game.Id) is { File: null } bad ? bad.Error : null;
        else if (picker.ChosenUrl is { } url) error = await WebCoverSearch.SaveFromUrlAsync(Http, url, folder, game.Id) is { File: null } bad ? bad.Error : null;
        else if (picker.Chosen is { } chosen) error = await CoverSearch.SaveCustomAsync(Http, chosen, folder, game.Id) is null ? "não foi possível baixar" : null;
        else return;
        if (error is not null) { SetStatus("Não deu para usar essa capa: " + error, "WarnBrush"); return; }
        SetStatus($"Capa de {game.Name} trocada.", "OkBrush");
        OnGameChanged(game.Id);
    }

    private void Play(InstalledGame game)
    {
        if (string.IsNullOrWhiteSpace(game.LaunchTarget)) { SetStatus("Não sei como abrir este jogo. Abra pela loja dele.", "WarnBrush"); return; }
        if (game.ExeName is not null && AppServices.Settings.AutoMeasureGames && !AppServices.GameMeasure.IsMeasuring)
            AppServices.GameMeasure.Start(game, GameAutoPlan.Ready(AppServices.GameLibrary.Get(game.Id)));   // guarda o FPS na aba Desempenho, sem clicar em nada
        try
        {
            if (!LaunchWithOptions(game))
            {
                string folder = IsExe(game.LaunchTarget) ? Path.GetDirectoryName(game.LaunchTarget) ?? "" : "";
                Process.Start(new ProcessStartInfo(game.LaunchTarget, game.LaunchArguments ?? "") { UseShellExecute = true, WorkingDirectory = folder });
            }
            SetStatus($"Abrindo {game.Name}...", "OkBrush");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            AppServices.GameMeasure.Stop();
            SetStatus("Não foi possível abrir: " + ex.Message, "BadBrush");
        }
    }

    /// <summary>Abre o jogo com a janela escolhida, quando ele aceita. Devolve false para abrir do jeito normal.</summary>
    private bool LaunchWithOptions(InstalledGame game)
    {
        var settings = AppServices.GameLibrary.Get(game.Id);
        if (settings.WindowMode == GameWindowMode.Padrao && string.IsNullOrWhiteSpace(settings.ExtraArgs)) return false;
        if (!_engines.TryGetValue(game.Id, out var engine)) engine = _engines[game.Id] = GameWindow.DetectEngine(game.InstallPath);
        string args = GameWindow.CleanArgs(((GameWindow.LaunchArgs(engine, settings.WindowMode) ?? "") + " " + (settings.ExtraArgs ?? "")).Trim());
        if (args.Length == 0) return false;
        if (GameWindow.LaunchPlan(game, GameWindowService.SteamExe(), args, GameFiles.FindExePath(game)) is not { } plan) return false;
        Process.Start(new ProcessStartInfo(plan.File, plan.Arguments) { UseShellExecute = false, WorkingDirectory = plan.WorkingDirectory });
        return true;
    }
}
