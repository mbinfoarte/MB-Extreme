using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MBExtreme.Core.Progress;
using MBExtreme.Core.Tweaks;

namespace MBExtreme.UI.Pages;

/// <summary>Lista os ajustes de uma ou mais categorias, com caixa de marcação, risco e aviso.</summary>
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
            BuildRows();
        };
        Loaded += (_, _) => BuildRows();
        BuildFilters();
        BuildLevels();
        var (searchBox, search) = MBExtreme.UI.Controls.CompactPick.Search("Buscar ajuste...", 280);
        SearchBox = search;
        SearchBox.TextChanged += SearchBox_TextChanged;
        SearchHost.Child = searchBox;
    }

    private bool _games;
    private readonly List<(TweakLevel Level, Border Card, TextBlock Title)> _levelCards = new();

    /// <summary>
    /// Molde da aba Ajustes da Biblioteca de Jogos: três cartões grandes de nível, a barra de Aplicar logo abaixo e, no fim da linha
    /// da busca, as ferramentas que ficam dentro dela (Assistente, latência e Jogos e energia).
    /// </summary>
    internal TweaksPage ForGames()
    {
        _games = true;
        PageStack.Margin = new Thickness(40, 18, 40, 24);
        LevelHost.Visibility = Visibility.Collapsed;
        SearchHost.Margin = new Thickness(0);

        var cards = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -12, 12) };
        foreach (var (level, text) in new[]
        {
            (TweakLevel.Basic, "Só ajustes seguros. Bom para qualquer PC."), (TweakLevel.Advanced, "Seguros e moderados. Mais desempenho."),
            (TweakLevel.Extreme, "Todos, incluindo os de risco alto. Confira a lista antes."),
        })
        {
            var title = new TextBlock { FontSize = 18, FontWeight = FontWeights.Bold };
            var body = new StackPanel();
            body.Children.Add(title);
            body.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("MutedBrush") });
            var button = new Button
            {
                Content = body, Style = (Style)FindResource("GhostButton"), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(20, 16, 20, 16), HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, "Nível " + TweakSelection.LevelTitle(level));
            var frame = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 12, 0), Child = button };
            button.Click += (_, _) => MarkLevel(level);
            _levelCards.Add((level, frame, title));
            cards.Children.Add(frame);
        }
        int at = PageStack.Children.IndexOf(ToolsRow);
        PageStack.Children.Insert(at, cards);

        // a barra de Aplicar sobe para baixo dos cartões
        ((Panel)ApplyBar.Parent).Children.Remove(ApplyBar);
        ApplyBar.Margin = new Thickness(0, 0, 0, 12);
        PageStack.Children.Insert(at + 1, ApplyBar);

        var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (key, name, hint) in NavigationMap.GameTools)
        {
            var open = new Button
            {
                Content = name, ToolTip = hint, Style = (Style)FindResource("GhostButton"), Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0),
            };
            open.Click += (_, _) => MainWindow.Current?.Go(key);
            tools.Children.Add(open);
        }
        PageStack.Children.Insert(at + 2, tools);
        PaintLevels();
        return this;
    }

    private void PaintLevels()
    {
        foreach (var (level, card, title) in _levelCards)
        {
            bool on = _level == level;
            title.Text = (on ? "✓ " : "") + TweakSelection.LevelTitle(level);
            card.BorderBrush = on ? (Brush)FindResource("AccentBrush") : Brushes.Transparent;
            card.Background = on ? new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xC4, 0x00)) : Brushes.Transparent;
        }
    }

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
        Item("Restaurar originais", () => RestoreButton_Click(this, new RoutedEventArgs()));
        Item("Fazer com um especialista", Specialist.Open).ToolTip = "Um técnico da MB InfoArte otimiza o seu PC pelo acesso remoto (incluso nos planos anuais)";
        menu.IsOpen = true;
    }

    /// <summary>Quantos interruptores estão diferentes do PC agora; a barra de Aplicar só aparece quando há alguma.</summary>
    private void UpdatePending()
    {
        int pending = _states.Count(x => _boxes.TryGetValue(x.Tweak, out var box) && (box.IsChecked == true) != (x.Applied == true));
        ApplyBar.Visibility = pending > 0 ? Visibility.Visible : Visibility.Collapsed;
        PendingText.Text = !_games ? TweakSelection.PendingText(pending) : pending == 1 ? "1 ajuste pronto para aplicar" : $"{pending} ajustes prontos para aplicar";
    }

    private void UpdateCounter()
    {
        string counter = TweakFilter.Counter(_states.Count(x => x.Applied == true), _states.Count);
        CounterText.Text = _level is { } level && !_games ? counter + " · " + TweakSelection.LevelHint(level) : counter;
    }

    private void DiscardButton_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Marcações descartadas: a lista mostra como o PC está agora.";
        _level = null;
        foreach (var level in LevelHost.Children.OfType<RadioButton>()) level.IsChecked = false;
        PaintLevels();
        StatusText.Foreground = (Brush)FindResource("MutedBrush");
        BuildRows();
    }

    /// <summary>Básico, Avançado e Extreme: botões grandes no visual das abas do módulo (ícone fino que acende dourado).</summary>
    private void BuildLevels()
    {
        LevelHost.Children.Clear();
        string group = "levels-" + Guid.NewGuid().ToString("N");
        foreach (var level in new[] { TweakLevel.Basic, TweakLevel.Advanced, TweakLevel.Extreme })
        {
            var button = new RadioButton
            {
                Content = TweakSelection.LevelTitle(level), GroupName = group, Style = (Style)FindResource("ChipToggle"),
                Margin = new Thickness(0, 0, 6, 0), ToolTip = TweakSelection.LevelHint(level),
            };
            var l = level;
            button.Checked += (_, _) => MarkLevel(l);
            LevelHost.Children.Add(button);
        }
    }

    private void MarkLevel(TweakLevel level)
    {
        int marked = 0;
        foreach (var (tweak, applied) in _states)
        {
            if (!_boxes.TryGetValue(tweak, out var box) || !box.IsEnabled) continue;
            bool on = TweakTypes.InLevel(tweak.Risk, level) || applied == true;
            box.IsChecked = on;
            if (on) marked++;
        }
        _level = level;
        PaintLevels();
        UpdateCounter();
        UpdatePending();
        StatusText.Text = level == TweakLevel.Extreme ? "Extreme inclui ajustes de risco alto. Confira a lista antes de aplicar." : "";
        StatusText.Foreground = (Brush)FindResource("WarnBrush");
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
        var visible = _states.Where(x => TweakFilter.Matches(x.Tweak, _goal, search)).ToList();
        var host = RowsHost.Children.OfType<FrameworkElement>().FirstOrDefault(e => Equals(e.Tag, "pro-note"));
        RowsHost.Children.Clear();
        if (host is not null) RowsHost.Children.Add(host);
        var groups = _byArea
            ? TweakAreas.All.Select(a => (Key: (int)a.Area, a.Title, Items: visible.Where(x => TweakAreas.Of(x.Tweak) == a.Area).ToList()))
            : TweakTypes.All.Select(t => (Key: (int)t.Type, t.Title, Items: visible.Where(x => TweakTypes.Of(x.Tweak.Category, x.Tweak.Title + " " + x.Tweak.Description) == t.Type).ToList()));
        foreach (var (_, title, items) in groups)
        {
            if (items.Count == 0) continue;
            RowsHost.Children.Add(MBExtreme.UI.Controls.ItemRows.GroupHeader(title, $"{items.Count(i => i.Applied == true)} de {items.Count} ativos"));
            foreach (var (tweak, applied) in items.OrderBy(i => i.Tweak.Risk).ThenBy(i => i.Tweak.Title, StringComparer.CurrentCultureIgnoreCase))
                RowsHost.Children.Add(Row(tweak, applied));
        }
        EmptyText.Visibility = visible.Count == 0 && _states.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RowsHost.Children.Add(EmptyText);
    }

    /// <summary>Linha do ajuste: selos, descrição, aviso, o que falta para valer e o interruptor (borda amarela = mudança ainda não aplicada).</summary>
    private Border Row(Tweak tweak, bool? applied)
    {
        var box = UiTree.Free(_boxes[tweak]);
        box.Style = (Style)FindResource("Switch");
        System.Windows.Automation.AutomationProperties.SetName(box, tweak.Title);
        var seals = new List<Border> { MBExtreme.UI.Controls.ItemRows.Seal(TweakAreas.RiskSeal(tweak.Risk), MBExtreme.UI.Controls.ItemRows.LevelBrush((int)tweak.Risk)) };
        if (tweak.Recommended) seals.Add(MBExtreme.UI.Controls.ItemRows.Seal("Recomendado", "AccentBrush"));
        if (tweak.Badge.Length > 0) seals.Add(MBExtreme.UI.Controls.ItemRows.Seal(tweak.Badge, "MutedBrush"));
        if (applied is null) seals.Add(MBExtreme.UI.Controls.ItemRows.Seal("sem acesso", "MutedBrush"));
        string note = tweak.Warning.Length > 0 ? "Atenção: " + tweak.Warning : tweak.Effect.Length > 0 ? "Efeito: " + tweak.Effect : "";
        string hint = string.Join(" · ", new[] { TweakAreas.AfterText(tweak.After), tweak.CompatibilityText }.Where(x => x.Length > 0));
        var row = MBExtreme.UI.Controls.ItemRows.Row(null, tweak.Title, seals, tweak.Description, note, tweak.Warning.Length > 0, box, hint,
            highlighted: (box.IsChecked == true) != (applied == true));
        row.ToolTip = tweak.Details.Length > 0 ? tweak.Details : null;
        void Mark() => row.BorderBrush = (Brush)FindResource((box.IsChecked == true) != (applied == true) ? "AccentBrush" : "BorderBrush");
        box.Checked += (_, _) => Mark();
        box.Unchecked += (_, _) => Mark();
        return row;
    }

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
        CounterText.ToolTip = "Otimizações desta tela que já estão aplicadas no PC.";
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

    private static string CategoryTitle(TweakCategory category) => category switch
    {
        TweakCategory.Performance => "Desempenho",
        TweakCategory.Gaming => "Jogos e placa de vídeo",
        TweakCategory.Visual => "Efeitos visuais",
        TweakCategory.Privacy => "Privacidade, Iniciar e barra de tarefas",
        TweakCategory.Network => "Rede",
        TweakCategory.Storage => "Armazenamento",
        TweakCategory.Boot => "Inicialização e desligamento",
        TweakCategory.Peripherals => "Mouse e teclado",
        _ => category.ToString(),
    };

    private StackPanel BuildContent(Tweak tweak)
    {
        var panel = new StackPanel();

        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = tweak.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(Badge(RiskText(tweak.Risk), RiskBrush(tweak.Risk)));
        if (tweak.RequiresRestart) header.Children.Add(Badge("reiniciar", "MutedBrush"));
        if (tweak.Badge.Length > 0) header.Children.Add(Badge(tweak.Badge, "AccentBrush"));

        string more = string.Join("\n", new[] { tweak.Details, tweak.CompatibilityText }.Where(x => x.Length > 0));
        TextBlock? details = null;
        if (more.Length > 0)
        {
            var detailLine = Line(more, "MutedBrush", 12);
            detailLine.Visibility = Visibility.Collapsed;
            details = detailLine;
            var info = new Button
            {
                Content = "i", Width = 22, Height = 22, Padding = new Thickness(0), Margin = new Thickness(10, 0, 0, 0),
                FontWeight = FontWeights.Bold, FontSize = 12, Cursor = System.Windows.Input.Cursors.Hand,
                Style = (Style)FindResource("GhostButton"), ToolTip = "Como funciona", VerticalAlignment = VerticalAlignment.Center,
            };
            info.Click += (_, e) =>
            {
                detailLine.Visibility = detailLine.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                e.Handled = true;
            };
            header.Children.Add(info);
        }
        panel.Children.Add(header);

        panel.Children.Add(Line(tweak.Description, "TextBrush", 13));
        if (tweak.Effect.Length > 0) panel.Children.Add(Line("Efeito: " + tweak.Effect, "MutedBrush", 12));
        if (tweak.Warning.Length > 0) panel.Children.Add(Line("Atenção: " + tweak.Warning, "WarnBrush", 12));
        if (details is not null) panel.Children.Add(details);
        return panel;
    }

    private TextBlock Line(string text, string brush, double size) => new()
    {
        Text = text,
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 4, 0, 0),
        Foreground = (Brush)FindResource(brush),
    };

    private Border Badge(string text, string brush) => new()
    {
        Margin = new Thickness(10, 0, 0, 0),
        Padding = new Thickness(8, 2, 8, 2),
        CornerRadius = new CornerRadius(10),
        Background = (Brush)FindResource("Surface2Brush"),
        Child = new TextBlock { Text = text, FontSize = 11, Foreground = (Brush)FindResource(brush) },
    };

    private static string RiskText(TweakRisk risk) => risk switch
    {
        TweakRisk.Low => "risco baixo",
        TweakRisk.Medium => "risco médio",
        _ => "risco alto",
    };

    private static string RiskBrush(TweakRisk risk) => risk switch
    {
        TweakRisk.Low => "OkBrush",
        TweakRisk.Medium => "WarnBrush",
        _ => "BadBrush",
    };

    /// <summary>Recomendados, Seguros (risco baixo), Moderados (médio), Avançados (alto), Todos ou Nenhum.</summary>
    private void Mark(string tag)
    {
        if (tag == "None")
        {
            foreach (var (_, box) in _boxes) if (box.IsEnabled) box.IsChecked = false;
            StatusText.Text = "";
            return;
        }
        var group = Enum.Parse<TweakGroup>(tag);
        foreach (var (tweak, box) in _boxes)
            if (TweakSelection.InGroup(tweak, group) && box.IsEnabled) box.IsChecked = true;
        StatusText.Text = "";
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
            StatusText.Text = "Nenhuma alteração para aplicar.";
            StatusText.Foreground = (Brush)FindResource("MutedBrush");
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

        await RunAsync("Aplicando ajustes", work, RestorePointBox.IsChecked == true && work.Any(w => w.Apply));
    }

    private async void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        var work = _boxes.Keys.Where(t => t.HasBackup).Select(t => new TweakWork(t, false)).ToList();
        if (work.Count == 0)
        {
            StatusText.Text = "Não há nada para restaurar nesta página.";
            StatusText.Foreground = (Brush)FindResource("MutedBrush");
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
