using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MBExtreme.Core.Apps;
using MBExtreme.Core.Operations;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Programas: atualizações e instalações pelo winget (fonte oficial da Microsoft), uma de cada vez pela fila, com aviso quando o programa
/// está aberto e mensagens de erro em português; e o inventário de tudo que está instalado (instalador comum e Microsoft Store), com desinstalação acompanhada.
/// </summary>
public sealed partial class ProgramsPage : ToolPageBase
{
    private readonly Dictionary<WingetApp, CheckBox> _upgrades = new();
    private readonly Dictionary<CatalogApp, CheckBox> _installs = new();
    private IReadOnlyList<WingetApp> _lastUpgrades = Array.Empty<WingetApp>();
    private CancellationTokenSource? _cts;
    private readonly bool _uninstaller;

    public ProgramsPage() : this(false) { }

    /// <summary>startWithInventory: abre já na lista do que está instalado (tela Desinstalador).</summary>
    public ProgramsPage(bool startWithInventory) : base(startWithInventory ? "Desinstalador" : "Atualizar programas", "")
    {
        _uninstaller = startWithInventory;
        HideHeader();
        Body.Margin = new Thickness(0);
        Loaded += async (_, _) =>
        {
            if (Body.Children.Count > 0) return;
            if (startWithInventory) await ShowInventoryAsync();
            else { Render(Array.Empty<WingetApp>()); await SearchAsync(); }
        };
    }

    /// <summary>Título pequeno com a descrição na mesma linha.</summary>
    private UIElement Title(string title, string sub)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Bottom });
        row.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 2) });
        return row;
    }

    private static TextBlock Section(string text) => new() { Text = text, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = (Brush)Application.Current.FindResource("MutedBrush"), Margin = new Thickness(0, 6, 0, 4) };

    // ---------- roda (Atualizar) ----------

    private static readonly Color YellowColor = Color.FromRgb(0xFF, 0xC4, 0x00);
    /// <summary>Tempo de cada tipo aceso na roda ao mostrar o resultado da busca.</summary>
    private static readonly TimeSpan RevealStep = TimeSpan.FromMilliseconds(250);
    private readonly HealthWheelView _wheel = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _heroTitle = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _heroSub = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
    private Border? _hero;
    private readonly StackPanel _listHost = new();
    private IReadOnlyList<ProgramCategorySummary> _summaries = ProgramUpdates.Build(Array.Empty<WingetApp>(), false);
    private readonly string?[] _live = new string?[ProgramUpdates.Categories.Count];
    private readonly MBExtreme.Core.Diagnostics.WheelState?[] _liveState = new MBExtreme.Core.Diagnostics.WheelState?[ProgramUpdates.Categories.Count];
    private readonly List<(string Name, string Message)> _failures = new();
    private int _working = -1;
    private bool _searched, _searching, _updating;

    private Border Hero()
    {
        if (_hero is not null) return _hero;
        _heroSub.Foreground = Brush("MutedBrush");
        var root = new StackPanel();
        root.Children.Add(_heroTitle);
        root.Children.Add(_heroSub);
        root.Children.Add(_wheel);
        _wheel.ActionsFor = NodeActions;
        _wheel.NodeClicked += i =>
        {
            if (_searching || _updating || i < 0 || i >= _summaries.Count) return;
            _wheel.Selected = i;
            var s = _summaries[i];
            _heroSub.Text = s.Category.Title + ": " + (s.Items.Count == 0 ? s.Status.ToLowerInvariant() + "." : string.Join("; ", s.Items.Take(4).Select(a => a.Name)) + (s.Items.Count > 4 ? $" (+{s.Items.Count - 4})" : "") + ".");
            if (_groups.TryGetValue(s.Category.Id, out var g)) g.BringIntoView();
        };
        _hero = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(22, 18, 22, 8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 14),
            BorderBrush = Brush("BorderBrush"),
            Background = new RadialGradientBrush(Color.FromRgb(0x1A, 0x15, 0x05), Color.FromRgb(0x0C, 0x0C, 0x0E)) { RadiusX = 0.6, RadiusY = 0.6 },
            Child = root,
        };
        return _hero;
    }

    private void RefreshNodes()
    {
        var nodes = new List<WheelNode>(_summaries.Count);
        for (int i = 0; i < _summaries.Count; i++)
        {
            var s = _summaries[i];
            var c = s.Category;
            if (_live[i] is { } live) nodes.Add(new WheelNode(c.Title, live, _liveState[i] ?? MBExtreme.Core.Diagnostics.WheelState.Pending, c.Glyph, c.Title));
            else if (_searching) nodes.Add(new WheelNode(c.Title, "Aguardando", MBExtreme.Core.Diagnostics.WheelState.Pending, c.Glyph, c.Title));
            else nodes.Add(new WheelNode(c.Title, s.Status, s.State, c.Glyph, c.Title + ": " + s.Status));
        }
        _wheel.SetNodes(nodes);
        _wheel.Active = _working;
    }

    private int CheckedCount => _upgrades.Count(p => p.Value.IsChecked == true);

    private void SetCenter()
    {
        if (_searching) { _wheel.CenterButton.Content = null; return; }
        if (_updating)
        {
            _wheel.CenterButton.Content = CenterButton("Parar", false, "Parar a atualização", "Para depois do programa da vez. Nada fica pela metade.", () => { _cts?.Cancel(); return Task.CompletedTask; });
            return;
        }
        int n = CheckedCount;
        _wheel.CenterButton.Content = n > 0
            ? CenterButton("Atualizar", true, "Atualizar os programas marcados", "Atualiza os programas marcados na lista, um de cada vez, um tipo de cada vez.", () => RunAsync(upgrade: true))
            : CenterButton(_searched ? "Procurar de novo" : "Procurar", true, "Procurar versões novas", "Procura versões novas pelo winget. Não muda nada.", SearchAsync);
    }

    private Button CenterButton(string label, bool primary, string name, string tip, Func<Task> click)
    {
        var b = new Button { Content = label, Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"), Padding = new Thickness(18, 4, 18, 4), FontSize = 12.5, ToolTip = tip };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += async (_, _) => await click();
        return b;
    }

    /// <summary>Botão embaixo do nome do tipo: atualizar só os programas desse tipo.</summary>
    private FrameworkElement? NodeActions(int i)
    {
        if (_searching || _updating || i < 0 || i >= _summaries.Count || _summaries[i].Items.Count == 0) return null;
        var s = _summaries[i];
        var b = new Button { Content = "Atualizar", Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(8, 1, 8, 2), FontSize = 11 };
        System.Windows.Automation.AutomationProperties.SetName(b, "Atualizar: " + s.Category.Title);
        b.Click += async (_, _) => await UpdateAsync(s.Items);
        return b;
    }

    private void CenterText(string number, string caption, Brush color)
    {
        _wheel.Number.Visibility = number.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _wheel.Number.Text = number;
        _wheel.Number.Foreground = color;
        _wheel.Caption.Text = caption;
    }

    private void ShowResult()
    {
        int n = _lastUpgrades.Count;
        _wheel.Core.Running = false;
        _wheel.Core.Accent = YellowColor;
        _wheel.Core.Jump(100);
        CenterText(n > 0 ? n.ToString() : "OK", n == 1 ? "atualização" : n > 1 ? "atualizações" : "programas em dia",
            n > 0 ? new SolidColorBrush(YellowColor) : Brush("OkBrush"));
        _heroTitle.Text = n > 0 ? (n == 1 ? "1 programa com versão nova" : $"{n} programas com versão nova") : "Tudo em dia";
        _heroSub.Text = ProgramUpdates.Summary(_lastUpgrades);
        RefreshNodes();
        SetCenter();
        _wheel.RefreshActions();
    }

    private async Task SearchAsync()
    {
        if (_searching || _updating) return;
        _searching = true;
        Array.Clear(_live);
        Array.Clear(_liveState);
        _wheel.Selected = -1;
        _wheel.Core.Running = true;
        _wheel.Core.Jump(0);
        _wheel.Core.AnimateTo(35);
        CenterText("", "procurando", new SolidColorBrush(YellowColor));
        _heroTitle.Text = "Procurando versões novas...";
        _heroSub.Text = "Só leitura pelo winget, a loja oficial da Microsoft. Nada é instalado agora.";
        RefreshNodes();
        SetCenter();
        _wheel.RefreshActions();
        try
        {
            if (!await Task.Run(WingetService.IsAvailable))
            {
                _searching = false;
                _heroTitle.Text = "O winget não foi encontrado";
                _heroSub.Text = "Instale o \"Instalador de Aplicativo\" pela Microsoft Store e abra esta tela de novo.";
                _wheel.Core.Running = false;
                RefreshNodes();
                SetCenter();
                return;
            }
            var list = await Task.Run(WingetService.Upgradable);
            _lastUpgrades = list;
            _summaries = ProgramUpdates.Build(list, searched: true);
            // mostra o resultado tipo por tipo na roda
            for (int i = 0; i < _summaries.Count; i++)
            {
                _working = i;
                _live[i] = "Verificando...";
                RefreshNodes();
                _wheel.Core.AnimateTo(40 + 60.0 * (i + 1) / _summaries.Count);
                await Task.Delay(RevealStep);
                _live[i] = null;
            }
            _working = -1;
            _searched = true;
            _searching = false;
            Render(list);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException)
        {
            _searching = false;
            _working = -1;
            _wheel.Core.Running = false;
            _heroTitle.Text = "Não foi possível procurar";
            _heroSub.Text = ex.Message;
            RefreshNodes();
            SetCenter();
        }
    }

    /// <summary>Ícone de um programa do winget: o da lista, se for conhecido, senão as iniciais.</summary>
    private static FrameworkElement WingetIcon(string id, string name) => CompactPick.CatalogIcon(id, name);

    private readonly Dictionary<string, FrameworkElement> _groups = new();

    private void Render(IReadOnlyList<WingetApp> upgrades)
    {
        Body.Children.Clear();
        _upgrades.Clear();
        _installs.Clear();
        _groups.Clear();
        Body.Children.Add(Hero());
        if (_searched && !_searching) ShowResult();
        else if (!_searching)
        {
            _wheel.Core.Running = false;
            _wheel.Core.Jump(100);
            CenterText("", "programas", new SolidColorBrush(YellowColor));
            _heroTitle.Text = "Seus programas estão em dia?";
            _heroSub.Text = "Clique em Procurar no centro da roda. A busca só lê: não instala nem muda nada.";
            RefreshNodes();
        }

        // programas que não atualizaram da última vez, com o motivo
        if (_failures.Count > 0)
        {
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = "Não atualizaram", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brush("BadBrush") });
            foreach (var (name, message) in _failures)
                box.Children.Add(new TextBlock { Text = $"{name}: {message}", FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 3, 0, 0) });
            var card = CardOf(box);
            card.Margin = new Thickness(0, 0, 0, 12);
            Body.Children.Add(card);
        }

        // lista por tipo, com caixinhas (todas marcadas)
        _listHost.Children.Clear();
        _listHost.IsEnabled = true;
        foreach (var s in _summaries.Where(s => s.Items.Count > 0))
        {
            var group = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            group.Children.Add(Section($"{s.Category.Title.ToUpperInvariant()} · {s.Status.ToUpperInvariant()}"));
            var upGrid = CompactPick.Grid(6, 250);
            foreach (var app in s.Items)
            {
                var box = new CheckBox { IsChecked = true };
                System.Windows.Automation.AutomationProperties.SetName(box, "Atualizar: " + app.Name);
                box.Click += (_, _) => SetCenter();
                _upgrades[app] = box;
                upGrid.Children.Add(CompactPick.Card(box, WingetIcon(app.Id, app.Name), app.Name, $"{app.Version} → {app.Available}", CompactPick.Tag("Nova versão", "AccentBrush")));
            }
            group.Children.Add(upGrid);
            _groups[s.Category.Id] = group;
            _listHost.Children.Add(group);
        }
        if (upgrades.Count > 0)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var update = CompactPick.Button("Atualizar selecionados", primary: true);
            update.Click += async (_, _) => await RunAsync(upgrade: true);
            var all = CompactPick.Button("Marcar todos");
            all.Click += (_, _) => { foreach (var b in _upgrades.Values) b.IsChecked = true; SetCenter(); };
            var none = CompactPick.Button("Desmarcar todos");
            none.Click += (_, _) => { foreach (var b in _upgrades.Values) b.IsChecked = false; SetCenter(); };
            foreach (var b in new[] { update, all, none }) { b.Margin = new Thickness(0, 0, 8, 0); actions.Children.Add(b); }
            _listHost.Children.Add(actions);
            _listHost.Children.Add(new TextBlock { Text = "Um programa de cada vez, pelo winget. Se um programa estiver aberto, o MB avisa antes. Tudo fica registrado na Central Desfazer.",
                FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 2, 0, 0) });
        }
        Body.Children.Add(Free(_listHost));
        SetCenter();

        // instalar ferramentas úteis (como antes)
        Body.Children.Add(Section("INSTALAR FERRAMENTAS ÚTEIS"));
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var (searchBox, search) = CompactPick.Search("Buscar programa...", 240);
        search.Text = _query;
        DockPanel.SetDock(searchBox, Dock.Left);
        bar.Children.Add(searchBox);
        var install = CompactPick.Button("Instalar selecionados");
        install.Click += async (_, _) => await RunAsync(upgrade: false);
        install.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(install, Dock.Right);
        bar.Children.Add(install);
        bar.Children.Add(new FrameworkElement());
        Body.Children.Add(bar);
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        Body.Children.Add(chips);
        var grid = CompactPick.Grid(6, 250);
        var chipList = new List<System.Windows.Controls.Primitives.ToggleButton>();
        var cats = new[] { "Todos" }.Concat(WingetService.Catalog.Select(a => a.Category).Distinct().OrderBy(c => c)).ToList();
        foreach (string cat in cats)
        {
            int n = cat == "Todos" ? WingetService.Catalog.Count : WingetService.Catalog.Count(a => a.Category == cat);
            var chip = new System.Windows.Controls.Primitives.ToggleButton { Content = $"{cat} {n}", Style = (Style)FindResource("ChipToggle"), Margin = new Thickness(0, 2, 6, 2), IsChecked = cat == _category };
            string c = cat;
            chip.Click += (_, _) => { _category = c; foreach (var o in chipList) o.IsChecked = o == chip; Fill(); };
            chipList.Add(chip);
            chips.Children.Add(chip);
        }
        void Fill()
        {
            grid.Children.Clear();
            foreach (var app in WingetService.Catalog)
            {
                if (!_installs.TryGetValue(app, out var box))
                {
                    box = new CheckBox();
                    _installs[app] = box;
                }
                bool show = (_category == "Todos" || app.Category == _category)
                    && (_query.Length == 0 || app.Title.Contains(_query, StringComparison.OrdinalIgnoreCase) || app.Description.Contains(_query, StringComparison.OrdinalIgnoreCase));
                if (show) grid.Children.Add(CompactPick.Card(box, CompactPick.CatalogIcon(app.Id, app.Title), app.Title, app.Description));
            }
        }
        search.TextChanged += (_, _) => { _query = search.Text.Trim(); Fill(); };
        Fill();
        Body.Children.Add(grid);
    }

    private string _category = "Todos", _query = "";

    private async Task RunAsync(bool upgrade)
    {
        if (upgrade)
        {
            var chosen = _upgrades.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToList();
            if (chosen.Count == 0) { _heroSub.Text = "Marque na lista ao menos um programa para atualizar."; return; }
            await UpdateAsync(chosen);
            return;
        }
        var operations = _installs.Where(p => p.Value.IsChecked == true).Select(p => (IOperation)new WingetOperation(p.Key.Id, p.Key.Title, upgrade: false)).ToList();
        if (operations.Count == 0) { SetStatus("Selecione ao menos um programa para instalar.", "WarnBrush"); return; }
        await RunQueueAsync(operations, "Instalando, um de cada vez");
    }

    /// <summary>Atualiza um tipo de cada vez, na ordem da roda: o tipo da vez acende e o centro mostra o andamento e o programa.</summary>
    private async Task UpdateAsync(IReadOnlyList<WingetApp> chosen)
    {
        if (_searching || _updating) return;
        // programa aberto: a atualização costuma falhar ou pedir para fechar no meio
        _inventory ??= await Task.Run(InstalledPrograms.List);
        var processes = await Task.Run(ProcessPaths);
        var go = new List<WingetApp>();
        foreach (var app in chosen)
        {
            var program = InstalledPrograms.Match(_inventory, app.Name);
            var open = InstalledPrograms.RunningFrom(program?.InstallLocation, processes);
            if (open.Count > 0 && MessageBox.Show($"{app.Name} está aberto ({string.Join(", ", open)}).\n\nFeche o programa antes de atualizar. Atualizar mesmo assim?",
                    "Programa aberto", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) continue;
            go.Add(app);
        }
        var plan = ProgramUpdates.Plan(go);
        if (plan.Count == 0) { _heroSub.Text = "Nada para atualizar."; return; }

        var where = new Dictionary<IOperation, (int Cat, WingetApp App)>();
        var operations = new List<IOperation>();
        var totals = new int[_summaries.Count];
        var ok = new int[_summaries.Count];
        var failed = new int[_summaries.Count];
        var reboot = new bool[_summaries.Count];
        foreach (var (category, items) in plan)
        {
            int ci = ProgramUpdates.Categories.ToList().FindIndex(c => c.Id == category.Id);
            totals[ci] = items.Count;
            foreach (var app in items)
            {
                string name = app.Name;
                var op = new WingetOperation(app.Id, name, upgrade: true, onProgress: p => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_updating) return;
                    _wheel.Caption.Text = p.Phase switch
                    {
                        InstallPhase.Downloading => $"{name}: download {p.Percent:0}%",
                        InstallPhase.Installing => $"{name}: instalação {p.Percent:0}%",
                        _ => name,
                    };
                })));
                where[op] = (ci, app);
                operations.Add(op);
            }
        }
        int total = operations.Count, finished = 0;

        _updating = true;
        _failures.Clear();
        _listHost.IsEnabled = false;
        Array.Clear(_live);
        Array.Clear(_liveState);
        _wheel.Selected = -1;
        _wheel.Core.Running = true;
        _wheel.Core.Jump(0);
        CenterText("0%", plan[0].Items[0].Name, new SolidColorBrush(YellowColor));
        _heroTitle.Text = $"Atualizando {total} programa(s)...";
        _heroSub.Text = "Um de cada vez. A janela de um programa pode abrir e fechar sozinha durante a atualização.";
        RefreshNodes();
        SetCenter();
        _wheel.RefreshActions();

        void OnChanged(QueueItem item) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!where.TryGetValue(item.Operation, out var w)) return;
            int ci = w.Cat;
            if (item.State == OperationState.Running)
            {
                _working = ci;
                _live[ci] = ProgramUpdates.Progress(ok[ci] + failed[ci] + 1, totals[ci]);
                _liveState[ci] = MBExtreme.Core.Diagnostics.WheelState.Pending;
                _wheel.Caption.Text = w.App.Name;
                RefreshNodes();
                return;
            }
            if (item.State == OperationState.Pending) return;
            finished++;
            if (item.State is OperationState.Succeeded or OperationState.RebootRequired or OperationState.Skipped) ok[ci]++;
            else
            {
                failed[ci]++;
                _failures.Add((w.App.Name, item.Message.Length > 0 ? item.Message : "não atualizou."));
            }
            reboot[ci] |= item.State == OperationState.RebootRequired;
            if (ok[ci] + failed[ci] >= totals[ci])
            {
                var (status, state) = ProgramUpdates.Result(ok[ci], failed[ci], reboot[ci]);
                _live[ci] = status;
                _liveState[ci] = state;
            }
            double pct = 100.0 * finished / total;
            _wheel.Core.AnimateTo(pct);
            _wheel.Number.Text = $"{pct:0}%";
            RefreshNodes();
        }));

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        OperationQueue.Shared.Changed += OnChanged;
        string summary;
        try
        {
            var results = await Task.Run(() => OperationQueue.Shared.Run(operations, null, token));
            int done = results.Count(r => r.State is OperationState.Succeeded or OperationState.RebootRequired or OperationState.Skipped);
            int bad = results.Count(r => r.State is OperationState.Failed or OperationState.Cancelled);
            bool needReboot = results.Any(r => r.State == OperationState.RebootRequired);
            summary = $"{done} atualizado(s)" + (bad > 0 ? $", {bad} não atualizou(aram)" : "") + "." + (needReboot ? " Reinicie o PC para terminar." : "");
        }
        catch (InvalidOperationException ex)
        {
            summary = ex.Message;
        }
        finally
        {
            OperationQueue.Shared.Changed -= OnChanged;
        }
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);   // últimas mudanças da fila

        _working = -1;
        _wheel.Core.Running = false;
        _wheel.Core.AnimateTo(100);
        CenterText("100%", "concluído", Brush(_failures.Count > 0 ? "WarnBrush" : "OkBrush"));
        _heroTitle.Text = _failures.Count > 0 ? "Terminou, com programas que não atualizaram" : "Programas atualizados";
        _heroSub.Text = summary + " Procurando de novo para conferir...";
        RefreshNodes();
        _updating = false;
        await Task.Delay(1500);
        Array.Clear(_live);
        Array.Clear(_liveState);
        await SearchAsync();
    }

    private async Task RunQueueAsync(IReadOnlyList<IOperation> operations, string title)
    {
        Body.Children.Clear();
        Body.Children.Add(Heading(title));
        var lines = operations.ToDictionary(o => o, o =>
        {
            var t = new TextBlock { Text = "◻  " + o.Info.Title + " — na fila", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2), Foreground = Brush("MutedBrush") };
            Body.Children.Add(t);
            return t;
        });
        void OnChanged(QueueItem item) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!lines.TryGetValue(item.Operation, out var line)) return;
            string mark = item.State switch { OperationState.Running => "⏳", OperationState.Succeeded or OperationState.RebootRequired => "✔", OperationState.Pending => "◻", OperationState.Skipped => "–", _ => "✖" };
            line.Text = $"{mark}  {item.Operation.Info.Title} — {item.Message}";
            line.Foreground = Brush(item.State switch { OperationState.Succeeded => "OkBrush", OperationState.Failed or OperationState.Cancelled => "BadBrush", OperationState.Running => "TextBrush", _ => "MutedBrush" });
        }));

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        OperationQueue.Shared.Changed += OnChanged;
        try
        {
            SetStatus(title + "...");
            var results = await Task.Run(() => OperationQueue.Shared.Run(operations, null, token));
            int failed = results.Count(r => r.State == OperationState.Failed);
            bool reboot = results.Any(r => r.State == OperationState.RebootRequired);
            SetStatus($"{results.Count(r => r.State is OperationState.Succeeded or OperationState.RebootRequired)} concluído(s), {failed} com erro." + (reboot ? " Reinicie para terminar." : ""),
                failed == 0 ? "OkBrush" : "WarnBrush");
        }
        catch (InvalidOperationException ex)
        {
            SetStatus(ex.Message, "WarnBrush");
        }
        finally
        {
            OperationQueue.Shared.Changed -= OnChanged;
        }
    }

    private static IReadOnlyList<(string Name, string? Path)> ProcessPaths()
    {
        var list = new List<(string, string?)>();
        foreach (var p in Process.GetProcesses())
        {
            try { list.Add((p.ProcessName, p.MainModule?.FileName)); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
            finally { p.Dispose(); }
        }
        return list;
    }
}
