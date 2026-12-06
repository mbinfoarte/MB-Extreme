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
        SubtitleText.Text = subtitle;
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
        BuildMarks();
        BuildViews();
    }

    private bool _byArea = true;

    /// <summary>"Marcar": Recomendados, Seguros, Moderados, Avançados, Todos e Nenhum.</summary>
    private void BuildMarks()
    {
        MarkHost.Children.Clear();
        MarkHost.Children.Add(new TextBlock { Text = "Marcar:", Foreground = (Brush)FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
        foreach (var (tag, title) in new[] { ("Recommended", "Recomendados"), ("Safe", "Seguros"), ("Moderate", "Moderados"), ("Advanced", "Avançados"), ("All", "Todos"), ("None", "Nenhum") })
        {
            var button = new Button { Content = title, Tag = tag, Style = (Style)FindResource("GhostButton"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 6, 6) };
            button.Click += RecommendedButton_Click;
            MarkHost.Children.Add(button);
        }
    }

    /// <summary>"Ver por": parte do Windows (Privacidade, Explorador...) ou peça do PC (CPU, GPU...).</summary>
    private void BuildViews()
    {
        ViewHost.Children.Clear();
        ViewHost.Children.Add(new TextBlock { Text = "Ver por:", Foreground = (Brush)FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) });
        var chips = new List<ToggleButton>();
        foreach (var (byArea, title) in new[] { (true, "Parte do Windows"), (false, "Peça do PC") })
        {
            var chip = new ToggleButton { Style = (Style)FindResource("ChipToggle"), Content = title, IsChecked = byArea == _byArea, Tag = byArea };
            chip.Click += (_, _) =>
            {
                _byArea = (bool)chip.Tag;
                foreach (var c in chips) c.IsChecked = (bool)c.Tag == _byArea;
                ApplyFilter();
            };
            chips.Add(chip);
            ViewHost.Children.Add(chip);
        }
    }

    private void DiscardButton_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Marcações descartadas: a lista mostra como o PC está agora.";
        StatusText.Foreground = (Brush)FindResource("MutedBrush");
        BuildRows();
    }

    /// <summary>Básico, Avançado e Extreme: botões grandes no visual das abas do módulo (ícone fino que acende dourado).</summary>
    private void BuildLevels()
    {
        LevelHost.Children.Clear();
        string group = "levels-" + Guid.NewGuid().ToString("N");
        foreach (var (level, title, hint, glyph) in new[]
        {
            (TweakLevel.Basic, "Básico", "só risco baixo · seguro", "\uE73E"),
            (TweakLevel.Advanced, "Avançado", "baixo e médio · mais desempenho", "\uE945"),
            (TweakLevel.Extreme, "Extreme", "tudo, inclusive risco alto", "\uE7C1"),
        })
        {
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = hint, FontSize = 10.5, Opacity = 0.62, Margin = new Thickness(0, 1, 0, 0) });
            var button = new RadioButton { Content = text, Tag = glyph, GroupName = group, Style = (Style)FindResource("ToolTab") };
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
        string name = level switch { TweakLevel.Basic => "Básico", TweakLevel.Advanced => "Avançado", _ => "Extreme" };
        StatusText.Text = $"Nível {name}: {marked} otimização(ões) marcada(s). Revise e clique em Aplicar.";
        StatusText.Foreground = (Brush)FindResource(level == TweakLevel.Extreme ? "WarnBrush" : "MutedBrush");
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
        CounterText.Text = TweakFilter.Counter(states.Count(x => x.Applied == true), states.Count);
        CounterText.ToolTip = "Otimizações desta tela que já estão aplicadas no PC.";
        if (_categories.Length > 1 && source.Count < AppServices.Tweaks.Count)
            RowsHost.Children.Add(new TextBlock
            {
                Text = "Os ajustes de desempenho, jogos e rede fazem parte do plano Pro e aparecem aqui quando você assina.", Tag = "pro-note",
                FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 8), Foreground = (Brush)FindResource("WarnBrush"),
            });
        foreach (var (tweak, applied) in states)
            _boxes[tweak] = new CheckBox { IsChecked = applied == true };

        EmptyText = new TextBlock
        {
            Text = "Nenhuma otimização com esse filtro ou essa busca.", FontSize = 13, Margin = new Thickness(2, 8, 0, 8),
            Foreground = (Brush)FindResource("MutedBrush"), Visibility = Visibility.Collapsed,
        };
        ApplyFilter();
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
    private void RecommendedButton_Click(object sender, RoutedEventArgs e)
    {
        string tag = (sender as FrameworkElement)?.Tag as string ?? "Recommended";
        if (tag == "None")
        {
            foreach (var (_, box) in _boxes) box.IsChecked = false;
            StatusText.Text = "Nada marcado.";
            StatusText.Foreground = (Brush)FindResource("MutedBrush");
            return;
        }
        var group = Enum.Parse<TweakGroup>(tag);
        int marked = 0;
        foreach (var (tweak, box) in _boxes)
            if (TweakSelection.InGroup(tweak, group) && box.IsEnabled) { box.IsChecked = true; marked++; }
        StatusText.Text = $"{TweakSelection.Title(group)}: {marked} marcado(s). Clique em Aplicar alterações para confirmar.";
        StatusText.Foreground = (Brush)FindResource("MutedBrush");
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

    /// <summary>"Otimize com um especialista": abre a página dos pacotes no site.</summary>
    private void SpecialistButton_Click(object sender, RoutedEventArgs e) => Specialist.Open();
}
