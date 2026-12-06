using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Cleanup;
using MBExtreme.Core.Memory;
using MBExtreme.Core.Progress;
using MBExtreme.Core.Settings;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Escaneia o que pode ser limpo, mostra o resultado e limpa o que a pessoa marcar.</summary>
public partial class CleanupPage : UserControl
{
    private readonly Dictionary<CleanupItem, CheckBox> _boxes = new();
    private IReadOnlyList<CleanupItem>? _items;
    private CancellationTokenSource? _cts;

    public CleanupPage()
    {
        InitializeComponent();
        ProgressView.StopRequested += (_, _) => _cts?.Cancel();
        ProgressView.CloseRequested += (_, _) =>
        {
            MainView.Visibility = Visibility.Visible;
            BuildResults();
        };
        BuildMarks();
        Loaded += (_, _) => BuildRam();
    }

    /// <summary>Botões Marcar: Recomendados, Seguros, Seguros + Moderados, Só avançados, Todos e Nenhum.</summary>
    private void BuildMarks()
    {
        MarkHost.Children.Clear();
        MarkHost.Children.Add(new TextBlock { Text = "Marcar:", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
        foreach (var (mark, title) in CleanupSelection.Marks)
        {
            var button = new Button { Content = title, Style = (Style)FindResource("GhostButton"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 6, 6) };
            var m = mark;
            button.Click += (_, _) => Mark(m);
            MarkHost.Children.Add(button);
        }
    }

    private void Mark(CleanupMark mark)
    {
        if (_items is null) { SummaryText.Text = "Clique em Analisar primeiro."; return; }
        foreach (var (item, box) in _boxes) box.IsChecked = CleanupSelection.Marked(item, mark);
        UpdateSummary();
    }

    /// <summary>Cartão da memória RAM: quanto está em uso e o botão para liberar.</summary>
    private void BuildRam()
    {
        RamHost.Children.Clear();
        var memory = MemoryService.GetStatus();
        var free = new Button { Content = "Liberar memória RAM", Style = (Style)FindResource("GhostButton"),
            ToolTip = "Devolve ao Windows a memória parada dos programas abertos, sem fechar nenhum. Útil antes de um jogo pesado." };
        free.Click += FreeRam_Click;
        _freeRamButton = free;
        RamHost.Children.Add(ItemRows.Row(CompactTable.Glyph("\uE950"), $"Memória RAM: {100 - memory.FreePercent:0}% em uso", Array.Empty<Border>(),
            "O Windows já cuida da memória sozinho. Liberar ajuda antes de abrir um jogo ou programa pesado.", "", false, free));
    }

    private Button? _freeRamButton;

    private void OnlyWithBox_Click(object sender, RoutedEventArgs e) => BuildResults();

    private static string Format(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} B",
    };

    private async void ScanButton_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    /// <summary>Chamado pelo painel para começar a varredura assim que a página abre.</summary>
    public async void StartScan() => await ScanAsync();

    private async Task ScanAsync()
    {
        MainView.Visibility = Visibility.Collapsed;
        ProgressView.Begin("Analisando o computador", new[] { "Procurar" });

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        IProgress<ProgressEvent> progress = new Progress<ProgressEvent>(ProgressView.Report);
        var categories = CleanupCatalog.Create();

        try
        {
            _items = await Task.Run(() => CleanupService.ScanAll(categories, progress, token));
            long total = _items.Sum(i => i.Bytes);
            int withFiles = _items.Count(i => i.Files > 0);
            ProgressView.Finish($"{Format(total)} podem ser liberados",
                true, $"{withFiles} categorias com arquivos. Revise a lista e clique em Limpar selecionados.");
        }
        catch (OperationCanceledException)
        {
            _items = null;
            ProgressView.Finish("Análise interrompida.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _items = null;
            ProgressView.Finish("Não foi possível concluir a análise.", false, ex.Message);
        }
    }

    private void BuildResults()
    {
        var keep = _boxes.ToDictionary(p => p.Key.Category.Id, p => p.Value.IsChecked == true);
        RowsHost.Children.Clear();
        _boxes.Clear();
        CleanButton.IsEnabled = false;
        if (_items is null)
        {
            SummaryText.Text = "";
            FoundText.Text = "Clique em Analisar para ver o que dá para limpar.";
            WarningHost.Children.Clear();
            return;
        }

        FoundText.Text = $"{Format(_items.Where(i => !i.SizeUnknown).Sum(i => i.Bytes))} encontrados";
        bool onlyWith = OnlyWithBox.IsChecked == true;
        foreach (string group in CleanupGroups.All)
        {
            var items = _items.Where(i => i.Category.Group == group && (!onlyWith || i.HasSomething))
                .OrderBy(i => i.Category.Level).ThenByDescending(i => i.Bytes).ToList();
            if (items.Count == 0) continue;
            RowsHost.Children.Add(ItemRows.GroupHeader(group, items.Count.ToString()));
            foreach (var item in items)
            {
                var c = item.Category;
                bool on = keep.TryGetValue(c.Id, out bool was) ? was : item.HasSomething && c.DefaultSelected;
                var box = new CheckBox { IsChecked = on && item.HasSomething, IsEnabled = item.HasSomething };
                box.Checked += (_, _) => UpdateSummary();
                box.Unchecked += (_, _) => UpdateSummary();
                _boxes[item] = box;

                var seals = new List<Border> { ItemRows.Seal(CleanupGroups.Seal(c.Level), ItemRows.LevelBrush((int)c.Level)) };
                if (c.DefaultSelected) seals.Add(ItemRows.Seal("Recomendado", "AccentBrush"));
                if (c.MinAge is { } age) seals.Add(ItemRows.Seal(age.TotalDays >= 2 ? $"mais de {age.TotalDays:0} dias" : $"mais de {age.TotalHours:0} h", "MutedBrush"));

                var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
                right.Children.Add(new TextBlock
                {
                    Text = item.SizeUnknown ? "—" : item.HasSomething ? Format(item.Bytes) : "limpo",
                    FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right,
                    ToolTip = item.SizeUnknown ? "O tamanho só aparece depois de limpar." : null,
                });
                if (item.Files > 0 && c.Special == SpecialCleanup.None)
                {
                    var see = new Button { Content = $"{item.Files} arquivo(s) · ver", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(8, 0, 8, 1), FontSize = 11, Margin = new Thickness(0, 3, 0, 0) };
                    System.Windows.Automation.AutomationProperties.SetName(see, "Ver os arquivos de " + c.Title);
                    see.Click += (_, ev) => { ev.Handled = true; ShowPreview(c); };
                    right.Children.Add(see);
                }
                else if (item.Files > 0)
                    right.Children.Add(new TextBlock { Text = $"{item.Files} item(ns)", FontSize = 11, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Right });
                RowsHost.Children.Add(ItemRows.Row(box, c.Title, seals, c.Description, c.Note, c.Permanent || c.Level == CleanupLevel.Advanced, right,
                    opacity: item.HasSomething ? 1 : 0.6));
            }
        }
        RowsHost.Children.Add(new Border { Height = 10 });

        RowsHost.Children.Add(UiTree.Free(_previousHost));
        _ = ShowPreviousWindowsAsync();
        RowsHost.Children.Add(BuildExclusions());

        CleanButton.IsEnabled = true;
        UpdateSummary();
    }

    private readonly StackPanel _previousHost = new();

    private Brush Muted => (Brush)FindResource("MutedBrush");

    /// <summary>Instalação anterior do Windows: só mede. Apagar é com a Limpeza de Disco do próprio Windows (o jeito oficial e seguro).</summary>
    private async Task ShowPreviousWindowsAsync()
    {
        _previousHost.Children.Clear();
        string drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
        var found = await Task.Run(() => MBExtreme.Core.Storage.DiskMaintenance.FindPrevious(drive));
        if (found.Count == 0) return;
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = $"Instalações anteriores do Windows: {Format(found.Sum(f => f.Bytes))}", FontSize = 14, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = string.Join(", ", found.Select(f => f.Path)) + ". Servem para voltar à versão anterior do Windows nos primeiros dias depois de uma atualização grande. " +
                   "Para apagar com segurança, use a Limpeza de Disco do Windows > \"Limpar arquivos do sistema\" > \"Instalações anteriores do Windows\".",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Muted,
        });
        var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var open = new Button { Content = "Abrir a Limpeza de Disco do Windows", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 0, 10, 0) };
        open.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cleanmgr.exe", "/d " + drive) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { SummaryText.Text = "Não foi possível abrir a Limpeza de Disco: " + ex.Message; }
        };
        var components = new Button { Content = "Limpar componentes antigos das atualizações", Style = (Style)FindResource("GhostButton") };
        components.Click += (_, _) => MainWindow.Current?.Go("repair");
        components.ToolTip = "Abre o Reparo do Windows: use \"Limpar componentes antigos do Windows\" (DISM).";
        row.Children.Add(open);
        row.Children.Add(components);
        panel.Children.Add(row);
        _previousHost.Children.Add(Card(panel));
    }

    /// <summary>Pastas que a limpeza nunca toca, escolhidas por você (valem também para a limpeza semanal).</summary>
    private UIElement BuildExclusions()
    {
        var settings = AppServices.Settings;
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Pastas que nunca são limpas", FontSize = 14, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "Arquivos dentro destas pastas ficam de fora em todas as categorias, inclusive na limpeza semanal.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Muted,
        });
        if (settings.CleanupExcluded.Count == 0)
            panel.Children.Add(new TextBlock { Text = "Nenhuma.", FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0) });
        foreach (string folder in settings.CleanupExcluded.ToList())
        {
            var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var remove = new Button { Content = "Remover", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(10, 2, 10, 2) };
            System.Windows.Automation.AutomationProperties.SetName(remove, "Remover " + folder + " das pastas protegidas");
            remove.Click += (_, _) => { settings.CleanupExcluded.Remove(folder); SaveExclusions(); };
            DockPanel.SetDock(remove, Dock.Right);
            line.Children.Add(remove);
            line.Children.Add(new TextBlock { Text = folder, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(line);
        }
        var add = new Button { Content = "Adicionar pasta...", Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        add.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Pasta que a limpeza nunca deve tocar" };
            if (dialog.ShowDialog() == true) AddExclusion(dialog.FolderName);
        };
        panel.Children.Add(add);
        return Card(panel);
    }

    private void AddExclusion(string folder)
    {
        var settings = AppServices.Settings;
        if (!settings.CleanupExcluded.Contains(folder, StringComparer.OrdinalIgnoreCase)) settings.CleanupExcluded.Add(folder);
        SaveExclusions();
    }

    private void SaveExclusions()
    {
        AppServices.Settings.Save();
        CleanupService.Excluded = AppServices.Settings.CleanupExcluded.ToList();
        _ = ScanAsync();   // os tamanhos mudam: procura de novo
    }

    /// <summary>Mostra os maiores arquivos que a categoria apagaria (até 300), antes de limpar.</summary>
    private async void ShowPreview(CleanupCategory category)
    {
        var files = await Task.Run(() => CleanupService.Preview(category, DateTime.UtcNow));
        var list = new StackPanel();
        foreach (var (path, bytes, modified) in files)
        {
            var line = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var info = new TextBlock { Text = $"{Format(bytes)} · {modified:dd/MM/yyyy}", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(info, Dock.Right);
            var keep = new Button { Content = "Nunca limpar esta pasta", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(8, 1, 8, 1), FontSize = 11, Margin = new Thickness(12, 0, 0, 0) };
            string folder = Path.GetDirectoryName(path) ?? path;
            keep.Click += (s, _) => { AddExclusion(folder); ((Button)s).Content = "Protegida"; ((Button)s).IsEnabled = false; };
            DockPanel.SetDock(keep, Dock.Right);
            line.Children.Add(keep);
            line.Children.Add(info);
            line.Children.Add(new TextBlock { Text = path, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = path, VerticalAlignment = VerticalAlignment.Center });
            list.Children.Add(line);
        }
        if (files.Count == 0) list.Children.Add(new TextBlock { Text = "Nada para limpar nesta categoria agora.", Foreground = Muted });
        var root = new DockPanel { Margin = new Thickness(18) };
        var head = new TextBlock
        {
            Text = $"{category.Title}: {(files.Count >= 300 ? "os 300 maiores" : files.Count + "")} arquivo(s) que seriam apagados. Arquivos em uso ficam onde estão.",
            TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        new Window
        {
            Title = "Arquivos que seriam limpos", Width = 980, Height = 600, Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = root,
            Background = (Brush)FindResource("BgBrush"), Foreground = (Brush)FindResource("TextBrush"),
        }.ShowDialog();
    }

    private Border Card(UIElement child) => new()
    {
        Style = (Style)FindResource("Card"),
        Padding = new Thickness(18, 14, 18, 14),
        Margin = new Thickness(0, 0, 0, 10),
        Child = child,
    };

    private void UpdateSummary()
    {
        var marked = _boxes.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToList();
        long bytes = marked.Where(i => !i.SizeUnknown).Sum(i => i.Bytes);
        SummaryText.Text = $"{marked.Count} marcado(s) · {Format(bytes)}" + (marked.Any(i => i.SizeUnknown) ? " ou mais" : "");

        // o que some de vez fica em destaque antes de limpar
        WarningHost.Children.Clear();
        var permanent = marked.Where(i => i.Category.Permanent).ToList();
        if (permanent.Count == 0) return;
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "⚠ Atenção, isto some de vez com o que está marcado:", FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("WarnBrush") });
        foreach (var i in permanent)
            panel.Children.Add(new TextBlock { Text = $"• {i.Category.Title}: {i.Category.Note}", FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("WarnBrush"), Margin = new Thickness(0, 2, 0, 0) });
        WarningHost.Children.Add(new Border
        {
            BorderBrush = (Brush)FindResource("WarnBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 10, 0, 0), Child = panel,
        });
    }

    private async void CleanButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = _boxes.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToList();
        if (selected.Count == 0)
        {
            SummaryText.Text = "Marque ao menos um item.";
            return;
        }

        MainView.Visibility = Visibility.Collapsed;
        ProgressView.Begin("Limpando o computador", new[] { "Arquivos" });

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        IProgress<ProgressEvent> progress = new Progress<ProgressEvent>(ProgressView.Report);

        try
        {
            var result = await Task.Run(() =>
            {
                long freed = 0;
                int deleted = 0, skipped = 0;
                for (int i = 0; i < selected.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    progress.Report(new ProgressEvent("Arquivos", 85.0 * i / Math.Max(1, selected.Count),
                        $"Limpando ({i + 1} de {selected.Count}): {selected[i].Category.Title}"));
                    var r = CleanupService.Clean(selected[i].Category, DateTime.UtcNow, token);
                    MBExtreme.Core.Operations.OperationJournal.Shared.Record(
                        new MBExtreme.Core.Operations.OperationInfo("cleanup." + selected[i].Category.Title, MBExtreme.Core.Operations.OperationKind.Cleanup, "Limpeza: " + selected[i].Category.Title),
                        MBExtreme.Core.Operations.OperationResult.Ok($"{r.FilesDeleted} arquivo(s), {r.FreedBytes / (1024 * 1024)} MB liberados; {r.FilesSkipped} em uso ficaram."), DateTimeOffset.Now);
                    freed += r.FreedBytes;
                    deleted += r.FilesDeleted;
                    skipped += r.FilesSkipped;
                }

                progress.Report(new ProgressEvent("Arquivos", 100, "Concluído"));
                return (freed, deleted, skipped);
            });

            long total = result.freed;
            AppServices.Settings.CleanupFreedTotalBytes += result.freed;
            AppServices.Settings.Save();
            var lines = new List<string> { $"{result.deleted} item(ns) limpos." };
            if (result.skipped > 0) lines.Add($"{result.skipped} estavam em uso e foram mantidos.");
            ProgressView.Finish($"{Format(total)} liberados", true, string.Join("\n", lines));
            _items = null;
        }
        catch (OperationCanceledException)
        {
            ProgressView.Finish("Limpeza interrompida. O que já foi apagado não volta.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ProgressView.Finish("Não foi possível concluir a limpeza.", false, ex.Message);
        }
    }

    private async void FreeRam_Click(object sender, RoutedEventArgs e)
    {
        if (_freeRamButton is not { } button) return;
        button.IsEnabled = false;
        try
        {
            var allowlist = AppServices.Settings.MemoryAllowlist.ToList();
            double before = 100 - MemoryService.GetStatus().FreePercent;
            var result = await Task.Run(() =>
            {
                try { MemoryXrayProbe.QuickFree(allowlist); }   // fecha os ajudantes de fundo e para serviços seguros
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { }
                return MemoryService.Clean(allowlist);
            });
            double after = 100 - MemoryService.GetStatus().FreePercent;
            button.Content = $"Memória: {before:0}% → {after:0}%";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            button.Content = "Não foi possível liberar";
        }
        finally
        {
            button.IsEnabled = true;
        }
    }
}
