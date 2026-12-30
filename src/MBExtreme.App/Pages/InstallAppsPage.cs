using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MBExtreme.Core.Apps;
using MBExtreme.Core.Operations;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Instalar programas: todas as categorias à vista, cada uma com os seus programas (marcar e instalar de uma vez), kits prontos e busca.
/// Durante a instalação, o quadro do alto mostra cada programa com a barra do download e a da instalação.
/// Tudo pelo winget, direto da fonte oficial.
/// </summary>
public sealed class InstallAppsPage : UserControl
{
    /// <summary>Quantos ao mesmo tempo: os downloads andam juntos; a instalação o winget faz uma por vez.</summary>
    private const int AtOnce = 3;
    private const double ColumnWidth = 232;

    private readonly Dictionary<string, CheckBox> _boxes = new();
    private readonly Dictionary<string, TextBlock> _states = new();
    private readonly List<(string Title, StackPanel Panel, List<(FrameworkElement Row, string Text)> Items)> _groups = new();
    private readonly Dictionary<string, InstallProgressCard> _cards = new();
    private ISet<string> _installed = new HashSet<string>();
    private readonly TextBox _search;
    private readonly Grid _columns = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _nothing = new() { Text = "Nenhum programa com esse nome.", FontSize = 13, Visibility = Visibility.Collapsed, Margin = new Thickness(2, 10, 0, 0) };
    private readonly TextBlock _status = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Border _progress = new() { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 8), Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBlock _progressTitle = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _progressList = new();
    private readonly Button _install, _clear, _close;
    private int _columnCount;
    private bool _busy;

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    public InstallAppsPage()
    {
        var root = new DockPanel { Margin = new Thickness(28, 18, 28, 14) };
        var head = new StackPanel();
        var titleRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        titleRow.Children.Add(new TextBlock { Text = "Programas", FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Bottom });
        titleRow.Children.Add(new TextBlock { Text = "Marque o que quer e clique em Instalar. Tudo vem direto do fabricante.", FontSize = 12, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 2), TextWrapping = TextWrapping.Wrap });
        head.Children.Add(titleRow);

        // barra única: busca, contador e o botão principal
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var (searchBox, search) = CompactPick.Search("Buscar programa...", 240);
        _search = search;
        _search.TextChanged += (_, _) => Filter();
        DockPanel.SetDock(searchBox, Dock.Left);
        bar.Children.Add(searchBox);
        _install = CompactPick.Button("Instalar", primary: true);
        _install.Click += async (_, _) => await InstallAsync();
        DockPanel.SetDock(_install, Dock.Right);
        bar.Children.Add(_install);
        _clear = CompactPick.Button("Desmarcar tudo");
        _clear.Click += (_, _) => { foreach (var b in _boxes.Values) b.IsChecked = false; };
        DockPanel.SetDock(_clear, Dock.Right);
        bar.Children.Add(_clear);
        _status.Margin = new Thickness(12, 0, 8, 0);
        bar.Children.Add(_status);
        head.Children.Add(bar);

        // kits prontos: faixa fina, um clique marca o kit
        head.Children.Add(new TextBlock { Text = "Kits prontos: um clique marca todos", FontSize = 12, Foreground = Res("MutedBrush"), Margin = new Thickness(0, 2, 0, 4) });
        var kits = new UniformGrid { Columns = 6, Margin = new Thickness(0, 0, -6, 10) };
        foreach (var kit in AppCatalog.Kits.OrderBy(k => k.Title, StringComparer.CurrentCulture))
        {
            var k = kit;
            var b = new Button { Style = (Style)Application.Current.FindResource("GhostButton"), Padding = new Thickness(8, 4, 8, 4), MinHeight = 34, Margin = new Thickness(0, 0, 6, 0), ToolTip = $"{kit.Description} {AppCatalog.InKit(kit.Key).Count} programas." };
            b.Content = new TextBlock { Text = kit.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            b.Click += (_, _) => MarkKit(k);
            kits.Children.Add(b);
        }
        head.Children.Add(kits);

        // quadro da instalação: aparece quando começa e fica até a pessoa fechar
        var progressHead = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        _close = CompactPick.Button("Fechar");
        _close.Click += (_, _) => _progress.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(_close, Dock.Right);
        progressHead.Children.Add(_close);
        progressHead.Children.Add(_progressTitle);
        var progress = new DockPanel();
        DockPanel.SetDock(progressHead, Dock.Top);
        progress.Children.Add(progressHead);
        progress.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 270, Content = _progressList });
        _progress.Child = progress;
        _progress.Background = Res("SurfaceBrush");
        _progress.BorderBrush = Res("AccentBrush");
        head.Children.Add(_progress);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var list = new StackPanel();
        list.Children.Add(_nothing);
        list.Children.Add(_columns);
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
        Content = root;

        BuildGroups();
        list.SizeChanged += (_, e) => Arrange(Math.Clamp((int)(e.NewSize.Width / ColumnWidth), 1, 6));
        UpdateCount();
        Loaded += async (_, _) => { if (!_busy) await CheckInstalledAsync(); };
    }

    // ---------------------------------------------------------------- lista por categoria

    private void BuildGroups()
    {
        foreach (string category in AppCatalog.Categories.OrderBy(c => c, StringComparer.CurrentCulture))
        {
            var entries = AppCatalog.All.Where(a => a.Category == category).OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            var (panel, items) = Group(category);
            foreach (var entry in entries)
            {
                var box = new CheckBox();
                box.Checked += (_, _) => UpdateCount();
                box.Unchecked += (_, _) => UpdateCount();
                _boxes[entry.Key] = box;
                var state = _states[entry.Key] = CompactPick.Tag("");
                var row = Row(box, CompactPick.CatalogIcon(entry.Id, entry.Title), entry.Title, state, entry.Description + (entry.Store ? " Vem da Microsoft Store." : ""));
                panel.Children.Add(row);
                items.Add((row, entry.Title + " " + entry.Description + " " + category));
            }
        }
        // sem instalação automática: abre o site do fabricante
        var (sitePanel, siteItems) = Group("Baixar no site oficial");
        foreach (var app in AppCatalog.SiteOnly.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            string url = app.Url;
            var open = new Button { Style = (Style)Application.Current.FindResource("GhostButton"), Content = "Abrir site", FontSize = 11, Padding = new Thickness(8, 1, 8, 2), MinHeight = 24 };
            System.Windows.Automation.AutomationProperties.SetName(open, "Abrir o site de " + app.Title);
            open.Click += (_, _) => OpenSite(url);
            var row = Row(null, CompactPick.CatalogIcon(app.Title, app.Title), app.Title, open, app.Description + " Este programa não tem instalação automática: baixe no site do fabricante.");
            sitePanel.Children.Add(row);
            siteItems.Add((row, app.Title + " " + app.Description));
        }
    }

    private (StackPanel Panel, List<(FrameworkElement, string)> Items) Group(string title)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 14, 18) };
        panel.Children.Add(new Border
        {
            BorderBrush = Res("BorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 0, 0, 5), Margin = new Thickness(0, 0, 0, 4),
            Child = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentBrush") },
        });
        var items = new List<(FrameworkElement, string)>();
        _groups.Add((title, panel, items));
        return (panel, items);
    }

    /// <summary>Linha fina: caixinha, ícone, nome e a situação à direita. Clicar em qualquer parte marca.</summary>
    private static Border Row(CheckBox? box, FrameworkElement icon, string title, FrameworkElement right, string tip)
    {
        var row = new DockPanel { LastChildFill = true };
        if (box is not null)
        {
            box.VerticalAlignment = VerticalAlignment.Center;
            box.LayoutTransform = new ScaleTransform(0.8, 0.8);
            box.Margin = new Thickness(0, 0, 4, 0);
            System.Windows.Automation.AutomationProperties.SetName(box, "Marcar " + title);
            DockPanel.SetDock(box, Dock.Left);
            row.Children.Add(box);
        }
        icon.Width = icon.Height = 20;
        icon.Margin = new Thickness(0, 0, 7, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);
        row.Children.Add(new TextBlock { Text = title, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var line = new Border { Child = row, MinHeight = 29, Padding = new Thickness(4, 0, 4, 0), CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, ToolTip = title + ": " + tip };
        if (box is not null)
        {
            var on = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xC4, 0x00));
            var hover = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
            void Paint() => line.Background = box.IsChecked == true ? on : line.IsMouseOver ? hover : Brushes.Transparent;
            line.Cursor = System.Windows.Input.Cursors.Hand;
            line.MouseEnter += (_, _) => Paint();
            line.MouseLeave += (_, _) => Paint();
            box.Checked += (_, _) => Paint();
            box.Unchecked += (_, _) => Paint();
            // a caixinha trata o clique dela; aqui chega só o clique no resto da linha
            line.MouseLeftButtonUp += (_, _) => { if (box.IsEnabled) box.IsChecked = box.IsChecked != true; };
        }
        return line;
    }

    /// <summary>
    /// Distribui as categorias em colunas de altura parecida, lendo de cima para baixo e da esquerda para a direita (ordem alfabética).
    /// Procura a menor altura em que todas cabem nas colunas.
    /// </summary>
    private void Arrange(int count, bool force = false)
    {
        if (count == _columnCount && !force) return;
        _columnCount = count;
        _columns.Children.Clear();
        _columns.ColumnDefinitions.Clear();
        var groups = _groups.Where(g => g.Items.Any(i => i.Row.Visibility == Visibility.Visible)).ToList();
        var heights = groups.Select(g => 2 + g.Items.Count(i => i.Row.Visibility == Visibility.Visible)).ToList();
        var split = ColumnLayout.Split(heights, count);
        for (int c = 0; c < count; c++)
        {
            _columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var column = new StackPanel();
            for (int g = 0; g < groups.Count; g++)
            {
                if (split[g] != c) continue;
                UiTree.Free(groups[g].Panel);
                column.Children.Add(groups[g].Panel);
            }
            Grid.SetColumn(column, c);
            _columns.Children.Add(column);
        }
        _nothing.Visibility = groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Filter()
    {
        string q = _search.Text.Trim();
        var compare = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        const System.Globalization.CompareOptions loose = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        foreach (var group in _groups)
            foreach (var (row, text) in group.Items)
                row.Visibility = q.Length == 0 || compare.IndexOf(text, q, loose) >= 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (_, panel, _) in _groups) UiTree.Free(panel);
        if (_columnCount > 0) Arrange(_columnCount, force: true);
    }

    private void OpenSite(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { _status.Text = "Não foi possível abrir o navegador. O endereço é " + url; }
    }

    private void MarkKit(AppKit kit)
    {
        if (_busy) return;
        int added = 0;
        foreach (var entry in AppCatalog.InKit(kit.Key))
            if (!_installed.Contains(entry.Id) && _boxes[entry.Key].IsChecked != true) { _boxes[entry.Key].IsChecked = true; added++; }
        _search.Text = "";
        _status.Text = added == 0 ? $"Kit {kit.Title}: tudo já está instalado ou marcado." : $"Kit {kit.Title}: {Programs(added)} a mais na sua lista.";
    }

    private static string Programs(int n) => n == 1 ? "1 programa" : $"{n} programas";

    private void UpdateCount()
    {
        int n = _boxes.Values.Count(b => b.IsChecked == true);
        _install.Content = n == 0 ? "Instalar" : $"Instalar ({n})";
        _install.IsEnabled = n > 0 && !_busy;
        _clear.IsEnabled = n > 0 && !_busy;
        if (!_busy) _status.Text = n == 0 ? "Nenhum programa marcado." : n == 1 ? "1 programa marcado." : $"{n} programas marcados.";
    }

    private async Task CheckInstalledAsync()
    {
        if (!await Task.Run(WingetService.IsAvailable))
        {
            _status.Text = "O winget não foi encontrado. Instale o \"Instalador de Aplicativo\" pela Microsoft Store para usar esta tela.";
            _status.Foreground = Res("WarnBrush");
            return;
        }
        var found = await Task.Run(() => WingetService.InstalledOf(AppCatalog.All.Select(a => a.Id)));
        if (_busy) return;   // começou a instalar enquanto procurava: vale o que a instalação disser
        _installed = found;
        foreach (var entry in AppCatalog.All)
        {
            // de 32 bits não marca: a lista do winget não diz se o instalado é o de 32 ou o de 64
            bool has = entry.Arch.Length == 0 && _installed.Contains(entry.Id);
            _states[entry.Key].Text = has ? "✔ Instalado" : "";
            _states[entry.Key].Foreground = Res("OkBrush");
        }
    }

    // ---------------------------------------------------------------- instalação

    private async Task InstallAsync()
    {
        if (_busy) return;
        var chosen = AppCatalog.All.Where(a => _boxes[a.Key].IsChecked == true).OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (chosen.Count == 0) return;
        if (OperationQueue.Shared.IsBusy) { _status.Text = "Já existe uma operação em andamento. Espere terminar para instalar."; return; }

        _cards.Clear();
        _progressList.Children.Clear();
        var operations = new List<IOperation>();
        var byOp = new Dictionary<IOperation, CatalogEntry>();
        foreach (var entry in chosen)
        {
            var card = new InstallProgressCard(CompactPick.CatalogIcon(entry.Id, entry.Title), entry.Title);
            _cards[entry.Key] = card;
            _progressList.Children.Add(card);
            var op = new WingetOperation(entry.Id, entry.Title, upgrade: false, entry.Arch, entry.Store, p => Dispatcher.BeginInvoke(new Action(() => card.Show(p))));
            operations.Add(op);
            byOp[op] = entry;
        }

        _busy = true;
        foreach (var b in _boxes.Values) b.IsEnabled = false;
        UpdateCount();
        _close.Visibility = Visibility.Collapsed;
        _progress.Visibility = Visibility.Visible;
        int finished = 0;
        void Title() => _progressTitle.Text = $"Instalando: {finished} de {chosen.Count} " + (finished == 1 ? "pronto" : "prontos");
        Title();
        _status.Text = "Pode continuar usando o PC. Não feche o MB Extreme.";

        void OnChanged(QueueItem item) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!byOp.TryGetValue(item.Operation, out var entry)) return;
            var card = _cards[entry.Key];
            if (item.State == OperationState.Pending) return;
            if (item.State == OperationState.Running) { card.Show(new InstallProgress(InstallPhase.Preparing)); card.BringIntoView(); return; }
            bool ok = item.State is OperationState.Succeeded or OperationState.RebootRequired;
            card.Finish(ok, item.Message);
            finished++;
            Title();
            _states[entry.Key].Text = ok ? "✔ Instalado" : "✖ Erro";
            _states[entry.Key].Foreground = Res(ok ? "OkBrush" : "BadBrush");
            if (ok) { _boxes[entry.Key].IsChecked = false; if (entry.Arch.Length == 0) _installed.Add(entry.Id); }
        }));
        OperationQueue.Shared.Changed += OnChanged;
        string end;
        try
        {
            var results = await Task.Run(() => OperationQueue.Shared.RunTogether(operations, AtOnce));
            int ok = results.Count(r => r.State is OperationState.Succeeded or OperationState.RebootRequired), bad = results.Count - ok;
            _progressTitle.Text = bad == 0 ? $"Terminou: {Programs(ok)} no lugar." : $"Terminou: {ok} no lugar e {bad} com erro.";
            end = bad == 0 ? "" : "Os que deram erro continuam marcados: clique em Instalar para tentar de novo.";
            if (results.Any(r => r.State == OperationState.RebootRequired)) end = ("Reinicie o PC para terminar. " + end).Trim();
        }
        catch (InvalidOperationException ex) { end = ex.Message; _progress.Visibility = Visibility.Collapsed; }
        finally
        {
            OperationQueue.Shared.Changed -= OnChanged;
            _busy = false;
            _close.Visibility = Visibility.Visible;
            foreach (var b in _boxes.Values) b.IsEnabled = true;
            UpdateCount();
        }
        if (end.Length > 0) _status.Text = end;
    }
}
