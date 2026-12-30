using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MBExtreme.Core.Progress;
using MBExtreme.Core.Tweaks;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Ajustes de uma ou mais categorias, no mesmo molde em Jogos, Manutenção e nas outras telas: em cima, sempre à vista, os níveis
/// (Básico, Avançado, Extreme e Todos) e o botão de Aplicar; embaixo, os ajustes em cartões de três ou quatro colunas, em camadas que abrem e fecham.
/// </summary>
public partial class TweaksPage : UserControl
{
    private readonly TweakCategory[] _categories;
    private readonly Dictionary<Tweak, CheckBox> _boxes = new();
    private CancellationTokenSource? _cts;
    private List<(Tweak Tweak, bool? Applied)> _states = new();
    private readonly List<ToggleButton> _filterChips = new();
    private TweakGoal _goal = TweakGoal.None;

    public TweaksPage(string title, string subtitle, params TweakCategory[] categories)
    {
        InitializeComponent();
        TitleText.Text = title;
        SubtitleText.Text = subtitle + " Tudo volta pela Central Desfazer.";
        _categories = categories;

        ProgressView.StopRequested += (_, _) => _cts?.Cancel();
        ProgressView.CloseRequested += (_, _) =>
        {
            MainView.Visibility = Visibility.Visible;
            _level = null;
            PaintLevels();
            Say("");
            BuildRows();
        };
        Loaded += (_, _) => BuildRows();
        BuildFilters();
        BuildLevels();
        var (searchBox, search) = MBExtreme.UI.Controls.CompactPick.Search("Buscar ajuste...", 220);
        SearchBox = search;
        SearchBox.TextChanged += SearchBox_TextChanged;
        SearchHost.Child = searchBox;
    }

    private readonly List<(TweakLevel? Level, Border Card)> _levelCards = new();

    /// <summary>Na aba Ajustes de Jogos, os atalhos das ferramentas que ficam dentro dela (Assistente, latência e Jogos e energia).</summary>
    internal TweaksPage ForGames()
    {
        HeadStack.Margin = new Thickness(40, 14, 40, 0);
        foreach (var (key, name, hint) in NavigationMap.GameTools)
        {
            var open = new Button { Content = name, ToolTip = hint, Style = (Style)FindResource("GhostButton"), FontSize = 12.5, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0) };
            open.Click += (_, _) => MainWindow.Current?.Go(key);
            ShortcutHost.Children.Add(open);
        }
        return this;
    }

    private static readonly Brush Gold = new SolidColorBrush(PadParts.Yellow), GoldSoft = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xC4, 0x00));

    private void PaintLevels()
    {
        foreach (var (level, card) in _levelCards)
        {
            bool on = _level == level;
            card.BorderBrush = on ? Gold : Brushes.Transparent;
            card.Background = on ? GoldSoft : Brushes.Transparent;
        }
    }

    /// <summary>Texto curto embaixo dos botões; some quando não há nada a dizer.</summary>
    private void Say(string text, string brush = "MutedBrush")
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(brush);
        StatusText.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Foto da tela com um nível escolhido (só no modo de fotos).</summary>
    internal void ShowLevel(TweakLevel level) => PickLevel(level);

    private TextBox SearchBox { get; set; } = new();
    private TweakLevel? _level;

    private bool _byArea = true;

    /// <summary>"Mais opções": marcar por grupo, ver por parte do Windows ou peça do PC, restaurar originais e especialista.</summary>
    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), PlacementTarget = MoreButton, Placement = PlacementMode.Bottom };
        MenuItem Item(string text, Action click, bool isChecked = false)
        {
            var item = new MenuItem { Header = text, Style = (Style)FindResource("DarkMenuItem"), IsChecked = isChecked };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
            return item;
        }
        void Title(string text) => menu.Items.Add(new TextBlock
        {
            Text = text, FontSize = 11.5, Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(10, 8, 10, 4),
        });
        Title("Marcar");
        foreach (var (tag, title) in new[] { ("Recommended", "Recomendados"), ("Safe", "Só os seguros"), ("Moderate", "Moderados"), ("Advanced", "Avançados"), ("All", "Todos"), ("None", "Nenhum") })
            Item(title, () => Mark(tag));
        Title("Ver por");
        Item("Parte do Windows", () => { _byArea = true; ApplyFilter(); }, _byArea);
        Item("Peça do PC", () => { _byArea = false; ApplyFilter(); }, !_byArea);
        menu.Items.Add(new Separator { Margin = new Thickness(6, 4, 6, 4), Background = (Brush)FindResource("BorderBrush") });
        Item("Criar ponto de restauração antes de aplicar", () => _restorePoint = !_restorePoint, _restorePoint);
        Item("Restaurar originais", () => RestoreButton_Click(this, new RoutedEventArgs()));
        Item("Fazer com um especialista", Specialist.Open).ToolTip = "Um técnico da MB InfoArte otimiza o seu PC pelo acesso remoto (incluso nos planos anuais)";
        menu.IsOpen = true;
    }

    private bool _restorePoint = true;
    private bool _marking;

    private bool IsPending(Tweak tweak, bool? applied) => _boxes.TryGetValue(tweak, out var box) && (box.IsChecked == true) != (applied == true);

    /// <summary>Quantas marcações estão diferentes do PC agora: o Aplicar acende com a conta e o cartão mudado fica com a borda amarela.</summary>
    private void UpdatePending()
    {
        if (_marking) return;
        int pending = 0;
        foreach (var (tweak, applied) in _states)
        {
            bool changed = IsPending(tweak, applied);
            if (changed) pending++;
            if (_cards.TryGetValue(tweak, out var card)) PaintCard(card, changed);
        }
        ApplyButton.Content = TweakSelection.ApplyText(pending);
        ApplyButton.IsEnabled = pending > 0;
        DiscardButton.Visibility = pending > 0 ? Visibility.Visible : Visibility.Hidden;
    }

    private void PaintCard(Border card, bool changed)
    {
        card.BorderBrush = changed ? Gold : (Brush)FindResource("BorderBrush");
        card.Background = changed ? GoldSoft : (Brush)FindResource("SurfaceBrush");
    }

    private void UpdateCounter() => CounterText.Text = TweakFilter.Counter(_states.Count(x => x.Applied == true), _states.Count);

    private void DiscardButton_Click(object sender, RoutedEventArgs e)
    {
        Say("Marcações descartadas: a lista mostra como o PC está agora.");
        _level = null;
        PaintLevels();
        BuildRows();
    }

    /// <summary>Básico, Avançado, Extreme e Todos: os botões principais da tela.</summary>
    private void BuildLevels()
    {
        foreach (TweakLevel? level in new TweakLevel?[] { TweakLevel.Basic, TweakLevel.Advanced, TweakLevel.Extreme, null })
        {
            string name = level is { } l ? TweakSelection.LevelTitle(l) : "Todos";
            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = name, FontSize = 19, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            body.Children.Add(new TextBlock { Text = TweakSelection.LevelCardText(level), FontSize = 12, Margin = new Thickness(0, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)FindResource("MutedBrush") });
            var button = new Button
            {
                Content = body, Style = (Style)FindResource("GhostButton"), Padding = new Thickness(8, 12, 8, 13), HorizontalAlignment = HorizontalAlignment.Stretch,
                ToolTip = level is { } hint ? TweakSelection.LevelHint(hint) : "Mostra todos os ajustes em camadas, sem marcar nada",
            };
            System.Windows.Automation.AutomationProperties.SetName(button, level is null ? "Ver todos os ajustes" : "Nível " + name);
            button.Click += (_, _) => PickLevel(level);
            var frame = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2), Margin = new Thickness(5, 0, 5, 0), Child = button };
            _levelCards.Add((level, frame));
            LevelHost.Children.Add(frame);
        }
        PaintLevels();
    }

    /// <summary>Nível: marca os ajustes dele, menos as preferências, e esconde os de risco maior. Todos: mostra a lista completa e não mexe nas marcações.</summary>
    private void PickLevel(TweakLevel? level)
    {
        _level = level;
        if (level is { } chosen)
        {
            _marking = true;
            foreach (var (tweak, applied) in _states)
                if (_boxes.TryGetValue(tweak, out var box)) box.IsChecked = TweakTypes.Marks(chosen, tweak) || applied == true;
            _marking = false;
        }
        PaintLevels();
        ApplyFilter();
        UpdatePending();
        Say(level == TweakLevel.Extreme ? "Extreme inclui ajustes de risco alto. Confira a lista antes de aplicar." : "", "WarnBrush");
    }

    /// <summary>Chips por objetivo (só na tela com várias categorias; nas telas de uma categoria fica só a busca).</summary>
    private void BuildFilters()
    {
        FilterHost.Children.Clear();
        _filterChips.Clear();
        if (_categories.Length <= 1) return;
        foreach (var (goal, title) in TweakFilter.Goals)
        {
            var chip = new ToggleButton
            {
                Style = (Style)FindResource("ChipToggle"), Content = title, IsChecked = goal == _goal,
                Margin = new Thickness(0, 0, 8, 6), Tag = goal,
            };
            chip.Click += (_, _) =>
            {
                _goal = (TweakGoal)chip.Tag;
                foreach (var c in _filterChips) c.IsChecked = (TweakGoal)c.Tag == _goal;
                ApplyFilter();
            };
            _filterChips.Add(chip);
            FilterHost.Children.Add(chip);
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    /// <summary>Monta a lista agrupada por peça (CPU, GPU, Memória...), só com o que passa no objetivo e na busca.</summary>
    private void ApplyFilter()
    {
        if (!IsLoaded && _states.Count == 0) return;
        string search = SearchBox.Text;
        // com um nível escolhido, a lista mostra o que cabe nele (as preferências ficam sem marcar) e o que já está ativo no PC
        var visible = _states.Where(x => TweakFilter.Matches(x.Tweak, _goal, search) && (_level is not { } level || TweakTypes.InLevel(x.Tweak.Risk, level) || x.Applied == true || IsPending(x.Tweak, x.Applied))).ToList();
        var host = RowsHost.Children.OfType<FrameworkElement>().FirstOrDefault(e => Equals(e.Tag, "pro-note"));
        RowsHost.Children.Clear();
        _cards.Clear();
        if (host is not null) RowsHost.Children.Add(host);
        var groups = _byArea
            ? TweakAreas.All.Select(a => (Key: (int)a.Area, a.Title, Items: visible.Where(x => TweakAreas.Of(x.Tweak) == a.Area).ToList()))
            : TweakTypes.All.Select(t => (Key: (int)t.Type, t.Title, Items: visible.Where(x => TweakTypes.Of(x.Tweak.Category, x.Tweak.Title + " " + x.Tweak.Description) == t.Type).ToList()));
        foreach (var (_, title, items) in groups)
        {
            if (items.Count == 0) continue;
            var cards = items.OrderBy(i => i.Tweak.Risk).ThenBy(i => i.Tweak.Title, StringComparer.CurrentCultureIgnoreCase).Select(i => (UIElement)Card(i.Tweak, i.Applied)).ToList();
            var body = PadParts.Tiles(_columns, 8, cards);
            RowsHost.Children.Add(Layer(title, $"{items.Count(i => i.Applied == true)} de {items.Count} ativos", body, search.Length > 0));
            RowsHost.Children.Add(body);
        }
        EmptyText.Visibility = visible.Count == 0 && _states.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RowsHost.Children.Add(EmptyText);
    }

    private readonly Dictionary<Tweak, Border> _cards = new();
    private readonly HashSet<string> _closed = new();
    private int _columns = 3;

    /// <summary>A janela mudou de largura: a lista passa a ter mais ou menos colunas.</summary>
    private void RowsHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        int columns = TweakSelection.Columns(e.NewSize.Width);
        if (!e.WidthChanged || columns == _columns) return;
        _columns = columns;
        // fora da medição da tela, para não remontar a lista no meio dela
        if (_states.Count > 0) Dispatcher.BeginInvoke(ApplyFilter);
    }

    /// <summary>Título de uma camada: um clique abre ou fecha os ajustes dela.</summary>
    private Button Layer(string title, string count, FrameworkElement body, bool searching)
    {
        var arrow = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Width = 20, VerticalAlignment = VerticalAlignment.Center, Foreground = Gold };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(arrow);
        line.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold });
        line.Children.Add(new TextBlock { Text = "  ·  " + count, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("MutedBrush") });
        var button = new Button { Content = line, Style = (Style)FindResource("LayerButton"), Margin = new Thickness(0, 10, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetName(button, title + ", " + count);
        void Show()
        {
            bool open = searching || !_closed.Contains(title);   // na busca, tudo que foi achado aparece
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            arrow.Text = open ? "\uE70D" : "\uE76C";
        }
        button.Click += (_, _) => { if (!_closed.Remove(title)) _closed.Add(title); Show(); };
        Show();
        return button;
    }

    /// <summary>Cartão do ajuste: marcação, nome, o que faz, aviso e selos. O clique vale no cartão inteiro; o texto completo fica na dica.</summary>
    private Border Card(Tweak tweak, bool? applied)
    {
        var box = UiTree.Free(_boxes[tweak]);
        box.Style = (Style)FindResource("GoldCheck");
        box.VerticalAlignment = VerticalAlignment.Top;
        box.Margin = new Thickness(0, 0, 10, 0);
        System.Windows.Automation.AutomationProperties.SetName(box, tweak.Title);

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = tweak.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(Short(tweak.Description, "MutedBrush"));
        if (tweak.Warning.Length > 0)
        {
            var warning = Short("Atenção: " + tweak.Warning, "WarnBrush");
            warning.MaxHeight = double.PositiveInfinity;   // o aviso aparece inteiro: é o que a pessoa precisa ler antes de marcar
            text.Children.Add(warning);
        }

        var seals = new WrapPanel { Margin = new Thickness(-6, 6, 0, 0) };
        void Seal(string name, string brush)
        {
            var seal = MBExtreme.UI.Controls.ItemRows.Seal(name, brush);
            seal.Margin = new Thickness(6, 0, 0, 2);
            seals.Children.Add(seal);
        }
        if (applied == true) Seal("Ativo", "TextBrush");
        Seal(TweakAreas.RiskSeal(tweak.Risk), MBExtreme.UI.Controls.ItemRows.LevelBrush((int)tweak.Risk));
        if (TweakTypes.IsPreference(tweak)) Seal("Preferência", "MutedBrush");
        else if (tweak.Recommended) Seal("Recomendado", "MutedBrush");
        if (tweak.Badge.Length > 0) Seal(tweak.Badge, "MutedBrush");
        if (applied is null) Seal("sem acesso", "MutedBrush");
        text.Children.Add(seals);

        var row = new DockPanel();
        DockPanel.SetDock(box, Dock.Left);
        row.Children.Add(box);
        row.Children.Add(text);
        var card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(11, 9, 11, 7), Cursor = System.Windows.Input.Cursors.Hand, Child = row };
        card.MouseLeftButtonUp += (_, _) => box.IsChecked = box.IsChecked != true;
        string full = string.Join("\n\n", new[]
        {
            tweak.Description, tweak.Effect.Length > 0 ? "Efeito: " + tweak.Effect : "", tweak.Warning.Length > 0 ? "Atenção: " + tweak.Warning : "",
            tweak.Details, TweakAreas.AfterText(tweak.After), tweak.CompatibilityText,
        }.Where(x => x.Length > 0));
        card.ToolTip = new ToolTip { Content = new TextBlock { Text = full, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 } };
        PaintCard(card, IsPending(tweak, applied));
        return _cards[tweak] = card;
    }

    /// <summary>Texto de até duas linhas; o resto fica na dica do cartão.</summary>
    private TextBlock Short(string text, string brush) => new()
    {
        Text = text, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 15, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        MaxHeight = 30, Margin = new Thickness(0, 3, 0, 0), Foreground = (Brush)FindResource(brush),
    };

    private static bool? SafeIsApplied(Tweak tweak)
    {
        try
        {
            return tweak.IsApplied();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException
                                       or InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private int _buildVersion;

    private async void BuildRows()
    {
        // Ler o estado de cada ajuste pode chamar o powercfg; isso roda fora da thread da interface.
        int version = ++_buildVersion;
        // na tela com todas as categorias, os ajustes Pro (desempenho, jogos e rede) só aparecem para quem tem o plano Pro
        var source = _categories.Length > 1 ? AppServices.AllowedTweaks() : AppServices.Tweaks;
        var candidates = source.Where(t => _categories.Contains(t.Category)).ToList();
        // ajustes de uma marca de placa de vídeo só aparecem em PCs com essa marca
        var states = await Task.Run(() => candidates.Where(t => t.IsAvailable).Select(t => (Tweak: t, Applied: SafeIsApplied(t))).ToList());
        if (version != _buildVersion) return;

        RowsHost.Children.Clear();
        _boxes.Clear();
        _states = states;
        UpdateCounter();
        if (_categories.Length > 1 && source.Count < AppServices.Tweaks.Count)
            RowsHost.Children.Add(new TextBlock
            {
                Text = "Os ajustes de desempenho, jogos e rede fazem parte dos planos pagos e aparecem aqui quando você assina.", Tag = "pro-note",
                FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 8), Foreground = (Brush)FindResource("WarnBrush"),
            });
        foreach (var (tweak, applied) in states)
        {
            var box = new CheckBox { IsChecked = applied == true };
            box.Checked += (_, _) => UpdatePending();
            box.Unchecked += (_, _) => UpdatePending();
            _boxes[tweak] = box;
        }

        EmptyText = new TextBlock
        {
            Text = "Nenhuma otimização com esse filtro ou essa busca.", FontSize = 13, Margin = new Thickness(2, 8, 0, 8),
            Foreground = (Brush)FindResource("MutedBrush"), Visibility = Visibility.Collapsed,
        };
        ApplyFilter();
        UpdatePending();
    }

    private TextBlock EmptyText { get; set; } = new();

    /// <summary>Recomendados, Seguros (risco baixo), Moderados (médio), Avançados (alto), Todos ou Nenhum.</summary>
    private void Mark(string tag)
    {
        // a marcação pode alcançar ajustes fora do nível: volta para Todos, para nada ficar marcado sem aparecer
        _level = null;
        _marking = true;
        if (tag == "None")
        {
            foreach (var box in _boxes.Values) box.IsChecked = false;
        }
        else
        {
            var group = Enum.Parse<TweakGroup>(tag);
            foreach (var (tweak, box) in _boxes)
                if (TweakSelection.InGroup(tweak, group)) box.IsChecked = true;
        }
        _marking = false;
        PaintLevels();
        ApplyFilter();
        UpdatePending();
        Say("");
    }

    private async void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        var work = new List<TweakWork>();
        var snapshot = _boxes.ToList();
        var currentStates = await Task.Run(() => snapshot.ToDictionary(p => p.Key, p => SafeIsApplied(p.Key) == true));
        foreach (var (tweak, box) in snapshot)
        {
            bool wanted = box.IsChecked == true;
            bool current = currentStates[tweak];
            if (wanted && !current) work.Add(new TweakWork(tweak, true));
            else if (!wanted && current && tweak.HasBackup) work.Add(new TweakWork(tweak, false));
        }

        if (work.Count == 0)
        {
            Say("Nenhuma alteração para aplicar.");
            return;
        }

        var risky = work.Where(w => w.Apply && w.Tweak.Risk == TweakRisk.High).ToList();
        if (risky.Count > 0)
        {
            string message = "Você marcou ajustes de risco alto:\n\n" +
                             string.Join("\n\n", risky.Select(w => $"• {w.Tweak.Title}\n  {w.Tweak.Warning}")) +
                             "\n\nDeseja continuar?";
            if (MessageBox.Show(message, "Confirmar ajustes de risco alto", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
        }

        await RunAsync("Aplicando ajustes", work, _restorePoint && work.Any(w => w.Apply));
    }

    private async void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        var work = _boxes.Keys.Where(t => t.HasBackup).Select(t => new TweakWork(t, false)).ToList();
        if (work.Count == 0)
        {
            Say("Não há nada para restaurar nesta página.");
            return;
        }

        string message = $"Restaurar os valores originais de {work.Count} ajuste(s)?";
        if (MessageBox.Show(message, "Restaurar originais", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        await RunAsync("Restaurando valores originais", work);
    }

    private async Task RunAsync(string title, IReadOnlyList<TweakWork> work, bool restorePoint = false)
    {
        MainView.Visibility = Visibility.Collapsed;
        ProgressView.Begin(title, new[] { "Ajustes" });

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var progress = new Progress<ProgressEvent>(ProgressView.Report);

        try
        {
            string? pointError = null;
            if (restorePoint)
            {
                ((IProgress<ProgressEvent>)progress).Report(new ProgressEvent("Ajustes", 2, "Criando um ponto de restauração..."));
                var (pointOk, error) = await Task.Run(() => MBExtreme.Core.Windows.RestorePointService.TryCreate("MB Extreme - antes das otimizações"));
                if (!pointOk) pointError = error ?? "erro desconhecido";
            }
            var outcomes = await Task.Run(() => TweakRunner.Run(work, progress, token));
            bool explorer = outcomes.Any(o => o.Success && o.Tweak.After == AfterApply.Explorer);
            if (explorer) await Task.Run(MBExtreme.Core.Windows.ExplorerRestart.Run);
            int ok = outcomes.Count(o => o.Success);
            var failed = outcomes.Where(o => !o.Success).ToList();
            bool restart = outcomes.Any(o => o.Success && o.Applied && o.Tweak.RequiresRestart);

            string summary = failed.Count == 0 ? $"{ok} ajuste(s) concluído(s)" : $"{ok} concluído(s), {failed.Count} com falha";
            var lines = failed.Take(4).Select(f => $"{f.Tweak.Title}: {f.Error}").ToList();
            if (restart) lines.Add("Reinicie o PC (ou saia e entre na conta) para concluir.");
            if (explorer) lines.Add("O Explorer foi reiniciado para os ajustes valerem.");
            if (outcomes.Any(o => o.Success && o.Tweak.After == AfterApply.SignOut)) lines.Add("Alguns ajustes valem depois de sair e entrar na conta.");
            if (pointError is not null) lines.Add("O ponto de restauração não foi criado: " + pointError);
            ProgressView.Finish(summary, failed.Count == 0, string.Join("\n", lines));
        }
        catch (OperationCanceledException)
        {
            ProgressView.Finish("Interrompido. Os ajustes já feitos continuam aplicados e podem ser restaurados.", false);
        }
        catch (Exception ex)
        {
            ProgressView.Finish("Não foi possível concluir.", false, ex.Message);
        }
    }

}
