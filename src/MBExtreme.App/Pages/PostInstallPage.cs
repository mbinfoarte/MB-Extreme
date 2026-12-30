using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MBExtreme.Core.Apps;
using MBExtreme.Core.Install;
using MBExtreme.Core.Operations;
using MBExtreme.Core.Tweaks;
using MBExtreme.Core.Windows;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Pós-formatação em 7 etapas (Proteção, Windows Update, Ativação, Limpar o Windows, Programas, Configurações, Revisar e executar).
/// À esquerda, as etapas; no meio, o que marcar; embaixo, o resumo e os botões. Nada roda antes de "Executar tudo".
/// As marcações ficam guardadas: se o PC reiniciar no meio, a tela volta como estava.
/// </summary>
public sealed class PostInstallPage : UserControl
{
    private PostInstallProfile _profile = PostInstallProfile.Balanced;
    private int _step;
    private bool _loaded, _busy, _batch;
    private CancellationTokenSource? _cts;

    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _rail = new() { Margin = new Thickness(0, 0, 18, 0) };
    private readonly ContentControl _host = new();
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock _summary = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
    private readonly Button _nextButton = new() { Content = "Próxima etapa", Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _runButton = new() { Padding = new Thickness(22, 7, 22, 7), Margin = new Thickness(10, 0, 0, 0) };
    private readonly ComboBox _endBox = new() { Width = 230, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel[] _panels = Enumerable.Range(0, 7).Select(_ => new StackPanel()).ToArray();

    private readonly CheckBox _restorePoint = new() { IsChecked = true };
    private readonly CheckBox _windowsUpdate = new();
    private readonly CheckBox _clockSync = new();
    private readonly List<(CheckBox Box, BloatApp App)> _apps = new();
    private readonly List<(CheckBox Box, CatalogEntry Program)> _programs = new();
    private readonly List<(CheckBox Box, Tweak Tweak)> _tweaks = new();
    private IReadOnlyList<string>? _updates;
    private ActivationState _activation = ActivationState.Unknown;
    private readonly List<string> _report = new();

    public PostInstallPage()
    {
        var root = new Grid { Margin = new Thickness(28, 20, 28, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        var titleLine = new WrapPanel();
        titleLine.Children.Add(new TextBlock { Text = "Pós-formatação", FontSize = 22, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        titleLine.Children.Add(ItemRows.Seal("7 etapas", "AccentBrush"));
        titleLine.Children.Add(ItemRows.Seal("Ponto de restauração antes", "OkBrush"));
        titleLine.Children.Add(ItemRows.Seal("Ajustes com volta", "OkBrush"));
        head.Children.Add(titleLine);
        head.Children.Add(new TextBlock
        {
            Text = "Deixa um Windows recém-instalado pronto. Passe pelas etapas, marque o que quiser e, no fim, clique em \"Executar tudo\". Nada é feito antes disso.",
            FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = B("MutedBrush"), Margin = new Thickness(0, 4, 0, 0),
        });
        head.Children.Add(_status);
        root.Children.Add(head);

        var middle = new Grid();
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        middle.Children.Add(_rail);
        _scroll.Content = _host;
        Grid.SetColumn(_scroll, 1);
        middle.Children.Add(_scroll);
        Grid.SetRow(middle, 1);
        root.Children.Add(middle);

        var bar = new Border
        {
            Background = B("SurfaceBrush"), BorderBrush = B("BorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 12, 0, 0),
        };
        var barGrid = new Grid();
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        barGrid.Children.Add(_summary);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        _endBox.Items.Add("No fim: não fazer mais nada");
        _endBox.Items.Add("No fim: fazer o diagnóstico final");
        _endBox.SelectedIndex = 1;
        _endBox.ToolTip = "O que fazer depois que tudo terminar";
        actions.Children.Add(_endBox);
        _nextButton.Style = (Style)FindResource("GhostButton");
        _nextButton.Click += (_, _) => Show(Math.Min(_step + 1, 6));
        actions.Children.Add(_nextButton);
        _runButton.Style = (Style)FindResource("PrimaryButton");
        _runButton.Click += async (_, _) => await RunAsync();
        actions.Children.Add(_runButton);
        Grid.SetColumn(actions, 1);
        barGrid.Children.Add(actions);
        bar.Child = barGrid;
        Grid.SetRow(bar, 2);
        root.Children.Add(bar);

        Content = root;
        Loaded += async (_, _) => { if (!_loaded) { _loaded = true; await LoadAsync(); } };
    }

    private Brush B(string key) => (Brush)FindResource(key);

    // ---------------------------------------------------------------- ISO e avisos (vêm da tela antiga)

    /// <summary>Pedido gravado pelo primeiro login de uma ISO do MB Extreme (ou null).</summary>
    public static IsoBuilder.FirstRun? FromIso()
    {
        try
        {
            string file = IsoBuilder.FirstRunMarker;
            return File.Exists(file) ? IsoBuilder.ReadFirstRun(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static IsoBuilder.FirstRun? TakeFromIso()
    {
        var run = FromIso();
        try { if (run is not null) File.Delete(IsoBuilder.FirstRunMarker); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return run;
    }

    private void SetStatus(string text, string brush = "MutedBrush")
    {
        _status.Text = text;
        _status.Foreground = B(brush);
        _status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task NoticeAsync()
    {
        if (TakeFromIso() is { } iso)
        {
            SetStatus("Este Windows veio de uma ISO do MB Extreme que pediu a pós-formatação" + (iso.Profile == "gamer" ? " com perfil Gamer" : "") +
                ". Revise as etapas e clique em \"Executar tudo\"." + (iso.Profile == "gamer" ? " Depois, aplique o perfil Gamer em Otimizar › Processos e inicialização." : ""), "OkBrush");
            return;
        }
        if (await Task.Run(Reinstall.HasSetupPartition))
        {
            SetStatus("A partição MB-SETUP da reinstalação ainda está no disco. Abra a aba \"Reinstalar sem pendrive\" para devolver os drivers e o espaço ao C:.", "WarnBrush");
            return;
        }
        var found = await Task.Run(() => FormatBackup.Find(FormatBackup.ReadyRoots()));
        if (found.Count > 0)
            SetStatus($"Achamos um backup de drivers e Wi-Fi de {found[0].Computer} ({found[0].Created:dd/MM/yyyy}). Para devolver tudo, abra \"Restaurar drivers e Wi-Fi\" na etapa Proteção.", "OkBrush");
    }

    // ---------------------------------------------------------------- leitura

    private async Task LoadAsync()
    {
        SetStatus("Lendo o sistema...");
        var names = await Task.Run(AppRemovalService.InstalledPackageNames);
        var installedApps = BloatCatalog.All.Where(a => AppRemovalService.IsInstalled(a, names)).ToList();
        var available = AppServices.AllowedTweaks();
        var tweaks = await Task.Run(() => available.Where(t => t.IsAvailable).Select(t => (Tweak: t, Applied: t.IsApplied() == true)).ToList());

        var saved = AppServices.Settings;
        var chosen = saved.PostInstallChosen.ToHashSet();
        bool resume = chosen.Count > 0;
        if (Enum.TryParse(saved.PostInstallProfile, out PostInstallProfile p)) _profile = p;

        BuildProtection(resume ? chosen.Contains("rp") : true);
        BuildActivation();
        BuildClean(installedApps, resume ? chosen : null);
        BuildPrograms(resume ? chosen : null);
        BuildSettings(tweaks, resume ? chosen : null);
        _windowsUpdate.IsChecked = resume ? chosen.Contains("wu") : true;
        BuildWindowsUpdate();

        foreach (var box in AllBoxes()) { box.Checked += (_, _) => Changed(); box.Unchecked += (_, _) => Changed(); }
        _step = resume ? Math.Clamp(saved.PostInstallStep, 0, 6) : 0;
        SetStatus(resume ? "Continuando de onde parou: as marcações foram guardadas antes de reiniciar." : "", "OkBrush");
        if (!resume) await NoticeAsync();
        Show(_step);

        // leituras demoradas depois que a tela já apareceu
        _ = Task.Run(PostInstallWizard.ReadActivation).ContinueWith(t => Dispatcher.BeginInvoke(() => { _activation = t.Result; BuildActivation(); Refresh(); }));
        _ = Task.Run(PostInstallWizard.SearchUpdates).ContinueWith(t => Dispatcher.BeginInvoke(() => { _updates = t.Result; BuildWindowsUpdate(); Refresh(); }));
        _ = Task.Run(() => WingetService.InstalledOf(AppCatalog.Common.Select(a => a.Id))).ContinueWith(t => Dispatcher.BeginInvoke(() => MarkInstalledPrograms(t.Result)));
    }

    private IEnumerable<CheckBox> AllBoxes() =>
        new[] { _restorePoint, _windowsUpdate, _clockSync }.Concat(_apps.Select(a => a.Box)).Concat(_programs.Select(p => p.Box)).Concat(_tweaks.Select(t => t.Box));

    private bool On(CheckBox box) => box.IsChecked == true && box.IsEnabled;

    // ---------------------------------------------------------------- etapas

    private StackPanel Section(int index, string intro)
    {
        var panel = _panels[index];
        panel.Children.Clear();
        panel.Children.Add(new TextBlock { Text = $"{index + 1}. {PostInstallWizard.Steps[index].Title}", FontSize = 18, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = intro, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = B("MutedBrush"), Margin = new Thickness(0, 2, 0, 12) });
        return panel;
    }

    private Border Switch(CheckBox box, string title, IEnumerable<Border> seals, string description, string note = "", bool warn = false)
    {
        // a mesma caixa é remontada quando a etapa se refaz (ex.: Windows Update depois da busca): solta da linha antiga antes
        UiTree.Free(box);
        box.Style = (Style)FindResource("Switch");
        return ItemRows.Row(null, title, seals, description, note, warn, box);
    }

    private Button Small(string text, RoutedEventHandler click, bool primary = false)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 8), Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton") };
        b.Click += click;
        return b;
    }

    private void BuildProtection(bool restorePoint)
    {
        var p = Section(0, "Antes de mudar qualquer coisa, o programa cria um ponto de restauração. Se algo der errado, dá para voltar o Windows como estava.");
        _restorePoint.IsChecked = restorePoint;
        p.Children.Add(Switch(_restorePoint, "Criar ponto de restauração antes", new[] { ItemRows.Seal("Recomendado", "OkBrush") },
            "Leva cerca de 2 minutos. O Windows guarda uma foto do sistema para você voltar se precisar."));
        p.Children.Add(ItemRows.Row(null, "Sistema", Array.Empty<Border>(), SystemText(), "Os itens das etapas já levam em conta esta versão do Windows: o que não existe nela fica de fora.", false, null));
        var more = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        more.Children.Add(Small("Restaurar drivers e Wi-Fi de um backup", (_, _) => MainWindow.Current?.Go("formatbackup")));
        p.Children.Add(more);
    }

    private void BuildWindowsUpdate()
    {
        var p = Section(1, "Instala as atualizações e os drivers que o próprio Windows oferece. Roda por último na fila, porque quase sempre pede reinício.");
        string found = _updates switch
        {
            null when _loaded => "Procurando atualizações...",
            null => "",
            { Count: 0 } => "Nenhuma atualização pendente agora.",
            { Count: 1 } => "1 atualização pendente.",
            _ => $"{_updates.Count} atualizações pendentes.",
        };
        p.Children.Add(Switch(_windowsUpdate, "Instalar as atualizações do Windows", new[] { ItemRows.Seal("Recomendado", "OkBrush"), ItemRows.Seal("Ação única", "MutedBrush") },
            "Usa o Windows Update do próprio Windows. O tempo varia com a internet.", found));
        if (_updates is { Count: > 0 })
        {
            foreach (var title in _updates.Take(8))
                p.Children.Add(new TextBlock { Text = "•  " + title, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = B("MutedBrush"), Margin = new Thickness(14, 1, 0, 1) });
            if (_updates.Count > 8) p.Children.Add(new TextBlock { Text = $"e mais {_updates.Count - 8}.", FontSize = 12, Foreground = B("MutedBrush"), Margin = new Thickness(14, 1, 0, 1) });
        }
        var more = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        more.Children.Add(Small("Abrir o Windows Update", (_, _) => OpenUri("ms-settings:windowsupdate")));
        p.Children.Add(more);
    }

    private void BuildActivation()
    {
        var p = Section(2, "Só mostra a situação da licença. O programa nunca ativa o Windows sozinho.");
        var (text, brush) = _activation switch
        {
            ActivationState.Activated => ("O Windows está ativado.", "OkBrush"),
            ActivationState.NotActivated => ("O Windows não está ativado. Use a chave que veio com o PC ou compre uma licença original.", "WarnBrush"),
            _ => ("Lendo a situação da licença...", "MutedBrush"),
        };
        var status = new TextBlock { Text = brush == "OkBrush" ? "Ativado" : brush == "WarnBrush" ? "Não ativado" : "...", FontWeight = FontWeights.SemiBold, Foreground = B(brush) };
        p.Children.Add(ItemRows.Row(null, "Ativação do Windows", new[] { ItemRows.Seal("Só leitura", "MutedBrush") }, text, "", false, status));
        var more = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        more.Children.Add(Small("Abrir a ativação do Windows", (_, _) => OpenUri("ms-settings:activation")));
        p.Children.Add(more);
    }

    private void BuildClean(IReadOnlyList<BloatApp> installed, ISet<string>? chosen)
    {
        var p = Section(3, "Aplicativos que vêm com o Windows e quase ninguém usa. Escolha um perfil para marcar de uma vez, ou marque um por um.");
        var profiles = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (PostInstallProfile prof in Enum.GetValues<PostInstallProfile>())
        {
            var b = Small(PostInstallPlan.Title(prof), (_, _) => Batch(() => ApplyProfile(prof)), prof == _profile);
            b.ToolTip = PostInstallPlan.Description(prof);
            profiles.Children.Add(b);
        }
        p.Children.Add(profiles);
        p.Children.Add(new TextBlock { Text = PostInstallPlan.Description(_profile), FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = B("MutedBrush"), Margin = new Thickness(0, 0, 0, 8) });

        if (_apps.Count == 0)
        {
            var marked = PostInstallPlan.Apps(_profile, installed).ToHashSet();
            foreach (var app in installed.OrderBy(a => a.Title, StringComparer.CurrentCulture))
                _apps.Add((new CheckBox { IsChecked = chosen?.Contains("app:" + app.Id) ?? marked.Contains(app) }, app));
        }
        p.Children.Add(ItemRows.GroupHeader("Aplicativos para remover", $"{_apps.Count} encontrados"));
        p.Children.Add(new TextBlock { Text = "Sem volta pelo programa: para ter de volta, instale pela Microsoft Store.", FontSize = 11.5, Foreground = B("WarnBrush"), Margin = new Thickness(0, 0, 0, 8) });
        foreach (var (box, app) in _apps)
        {
            int level = app.Level switch { AppRemovalLevel.Safe => 0, AppRemovalLevel.Caution => 1, _ => 2 };
            string seal = app.Level switch { AppRemovalLevel.Safe => "Pode remover", AppRemovalLevel.Caution => "Cuidado", _ => "Não recomendado" };
            Detach(box);
            p.Children.Add(Switch(box, app.Title, new[] { ItemRows.Seal(seal, ItemRows.LevelBrush(level)) }, app.Note));
        }
        if (_apps.Count == 0) p.Children.Add(new TextBlock { Text = "Nenhum dos aplicativos da lista está instalado.", Foreground = B("MutedBrush") });
    }

    private void ApplyProfile(PostInstallProfile profile)
    {
        _profile = profile;
        var apps = PostInstallPlan.Apps(profile, _apps.Select(a => a.App)).ToHashSet();
        foreach (var (box, app) in _apps) box.IsChecked = apps.Contains(app);
        var tweaks = PostInstallPlan.Tweaks(profile, _tweaks.Where(t => t.Box.IsEnabled).Select(t => t.Tweak)).ToHashSet();
        foreach (var (box, tweak) in _tweaks) if (box.IsEnabled) box.IsChecked = tweaks.Contains(tweak);
        BuildClean(_apps.Select(a => a.App).ToList(), null);
        Show(_step);
    }

    private void BuildPrograms(ISet<string>? chosen)
    {
        var p = Section(4, "Instalados pelo winget, o instalador oficial da Microsoft, direto do site de cada fabricante. Um de cada vez.");
        var kits = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var kit in AppCatalog.Kits.OrderBy(k => k.Title, StringComparer.CurrentCulture))
        {
            var b = Small("Kit " + kit.Title, (_, _) => Batch(() =>
            {
                var ids = AppCatalog.InKit(kit.Key).Select(a => a.Id).ToHashSet();
                foreach (var (box, prog) in _programs) if (box.IsEnabled && ids.Contains(prog.Id)) box.IsChecked = true;
            }));
            b.ToolTip = kit.Description;
            kits.Children.Add(b);
        }
        kits.Children.Add(Small("Desmarcar todos", (_, _) => Batch(() => { foreach (var (box, _) in _programs) box.IsChecked = false; })));
        p.Children.Add(kits);

        if (_programs.Count == 0)
            foreach (var prog in AppCatalog.Common)
                _programs.Add((new CheckBox { IsChecked = chosen?.Contains("prog:" + prog.Id) ?? false }, prog));

        foreach (var category in AppCatalog.Categories.OrderBy(c => c, StringComparer.CurrentCulture))
        {
            var items = _programs.Where(x => x.Program.Category == category).OrderBy(x => x.Program.Title, StringComparer.CurrentCulture).ToList();
            if (items.Count == 0) continue;
            p.Children.Add(ItemRows.GroupHeader(category, items.Count.ToString()));
            foreach (var (box, prog) in items)
            {
                Detach(box);
                var seals = box.IsEnabled ? new[] { ItemRows.Seal(PostInstallWizard.TimeText(PostInstallWizard.ProgramMinutes(prog.Id)), "MutedBrush") }
                                          : new[] { ItemRows.Seal("Já instalado", "OkBrush") };
                p.Children.Add(Switch(box, prog.Title, seals, prog.Description));
            }
        }
    }

    private void MarkInstalledPrograms(ISet<string> installed) => Batch(() =>
    {
        foreach (var (box, prog) in _programs)
            if (installed.Contains(prog.Id)) { box.IsChecked = false; box.IsEnabled = false; }
        BuildPrograms(null);
        if (_step == 4) Show(4);
    });

    private void BuildSettings(IReadOnlyList<(Tweak Tweak, bool Applied)> tweaks, ISet<string>? chosen)
    {
        var p = Section(5, "Ajustes do Windows, por parte do sistema. Todos guardam o valor original e se desfazem pela Central Desfazer.");
        if (_tweaks.Count == 0)
        {
            var marked = PostInstallPlan.Tweaks(_profile, tweaks.Where(t => !t.Applied).Select(t => t.Tweak)).ToHashSet();
            foreach (var (tweak, applied) in tweaks)
            {
                var box = new CheckBox { IsChecked = applied || (chosen?.Contains("tweak:" + tweak.Id) ?? marked.Contains(tweak)), IsEnabled = !applied };
                _tweaks.Add((box, tweak));
            }
            _clockSync.IsChecked = chosen?.Contains("clock") ?? true;
        }

        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        buttons.Children.Add(Small("Voltar ao recomendado", (_, _) => Batch(() => ApplyProfile(_profile))));
        buttons.Children.Add(Small("Desmarcar tudo", (_, _) => Batch(() => { foreach (var (box, _) in _tweaks) if (box.IsEnabled) box.IsChecked = false; _clockSync.IsChecked = false; })));
        p.Children.Add(buttons);

        p.Children.Add(ItemRows.GroupHeader("Ações únicas", "1"));
        Detach(_clockSync);
        p.Children.Add(Switch(_clockSync, "Acertar o relógio pela internet", new[] { ItemRows.Seal("Ação única", "MutedBrush"), ItemRows.Seal("Recomendado", "OkBrush") },
            "Liga o serviço de hora do Windows e acerta o relógio agora. Não tem o que desfazer."));

        foreach (var group in _tweaks.GroupBy(t => TweakAreas.Of(t.Tweak)).OrderBy(g => TweakAreas.Title(g.Key), StringComparer.CurrentCulture))
        {
            var items = group.OrderBy(t => t.Tweak.Title, StringComparer.CurrentCulture).ToList();
            p.Children.Add(ItemRows.GroupHeader(TweakAreas.Title(group.Key), items.Count.ToString()));
            foreach (var (box, tweak) in items)
            {
                var seals = new List<Border> { ItemRows.Seal(TweakAreas.RiskSeal(tweak.Risk), ItemRows.LevelBrush((int)tweak.Risk)) };
                if (!box.IsEnabled) seals.Add(ItemRows.Seal("Já está assim", "OkBrush"));
                else
                {
                    seals.Add(ItemRows.Seal("Dá para desfazer", "MutedBrush"));
                    if (tweak.Recommended) seals.Add(ItemRows.Seal("Recomendado", "OkBrush"));
                }
                Detach(box);
                string after = TweakAreas.AfterText(tweak.After);
                var row = ItemRows.Row(null, tweak.Title, seals, tweak.Description, tweak.Warning.Length > 0 ? "Atenção: " + tweak.Warning : "", tweak.Warning.Length > 0,
                    box, after.Length > 0 ? after : null, opacity: box.IsEnabled ? 1 : 0.6);
                box.Style = (Style)FindResource("Switch");
                p.Children.Add(row);
            }
        }
    }

    /// <summary>Tira o controle da linha antiga antes de pôr numa nova (a etapa é redesenhada).</summary>
    private static void Detach(FrameworkElement element)
    {
        if (element.Parent is Panel panel) panel.Children.Remove(element);
    }

    // ---------------------------------------------------------------- revisão e navegação

    private List<(IOperation Operation, double Minutes)> Plan()
    {
        var plan = new List<(IOperation, double)>();
        foreach (var (box, app) in _apps) if (On(box)) plan.Add((new AppRemovalOperation(app), 0.33));
        foreach (var (box, prog) in _programs) if (On(box)) plan.Add((new WingetOperation(prog.Id, prog.Title, upgrade: false), PostInstallWizard.ProgramMinutes(prog.Id)));
        foreach (var (box, tweak) in _tweaks) if (On(box)) plan.Add((new TweakOperation(tweak, apply: true), 0.1));
        if (On(_clockSync)) plan.Add((new ClockSyncOperation(), 0.25));
        if (On(_windowsUpdate)) plan.Add((new WindowsUpdateOperation(), -1));
        return plan;
    }

    private void BuildReview()
    {
        var p = Section(6, "Confira a ordem. Tudo roda um item de cada vez; você pode parar a qualquer momento.");
        int n = 1;
        void Line(string title, string time, string note = "") =>
            p.Children.Add(ItemRows.Row(new TextBlock { Text = $"{n++}", FontWeight = FontWeights.SemiBold, Foreground = B("AccentBrush"), Width = 22 },
                title, Array.Empty<Border>(), note, "", false, new TextBlock { Text = time, Foreground = B("MutedBrush") }));

        p.Children.Add(ItemRows.GroupHeader("Antes de tudo", ""));
        if (On(_restorePoint)) Line("Criar ponto de restauração", "~2 min");
        else p.Children.Add(new TextBlock { Text = "Sem ponto de restauração: se algo der errado, não dá para voltar o Windows como estava.", Foreground = B("WarnBrush"), TextWrapping = TextWrapping.Wrap });

        var plan = Plan();
        p.Children.Add(ItemRows.GroupHeader("Na fila", plan.Count.ToString()));
        foreach (var (op, minutes) in plan)
            Line(op.Info.Title, PostInstallWizard.TimeText(minutes), op is WindowsUpdateOperation ? "Por último, porque costuma pedir reinício." : "");
        if (plan.Count == 0) p.Children.Add(new TextBlock { Text = "Nada marcado nas etapas.", Foreground = B("MutedBrush") });

        p.Children.Add(ItemRows.GroupHeader("No fim", ""));
        p.Children.Add(new TextBlock { Text = (_endBox.SelectedIndex == 1 ? "O Painel inteligente faz uma análise para conferir como ficou. " : "") + "O relatório é salvo em Documentos.", Foreground = B("MutedBrush"), TextWrapping = TextWrapping.Wrap });
    }

    private void Show(int step)
    {
        if (_busy) return;
        _step = step;
        if (step == 6) BuildReview();
        _rail.Children.Clear();
        for (int i = 0; i < PostInstallWizard.Steps.Count; i++)
        {
            int index = i;
            bool current = i == step;
            var item = new Button
            {
                HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 4),
                Style = (Style)FindResource(current ? "PrimaryButton" : "GhostButton"),
                Content = new TextBlock { Text = $"{i + 1}   {PostInstallWizard.Steps[i].Title}", FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal },
            };
            item.Click += (_, _) => Show(index);
            _rail.Children.Add(item);
        }
        _host.Content = _panels[step];
        _scroll.ScrollToTop();
        Refresh();
    }

    /// <summary>Marca vários de uma vez e grava uma vez só no fim.</summary>
    private void Batch(Action change)
    {
        _batch = true;
        try { change(); }
        finally { _batch = false; }
        Changed();
    }

    private void Changed()
    {
        if (_batch) return;
        if (_step == 6) BuildReview();
        Refresh();
        Save();
    }

    private void Refresh()
    {
        var plan = Plan();
        int apps = _apps.Count(a => On(a.Box)), programs = _programs.Count(x => On(x.Box)), settings = _tweaks.Count(t => On(t.Box)) + (On(_clockSync) ? 1 : 0);
        double minutes = PostInstallWizard.EstimateMinutes(On(_restorePoint), apps, settings, _programs.Where(x => On(x.Box)).Select(x => PostInstallWizard.ProgramMinutes(x.Program.Id)));
        _summary.Text = PostInstallWizard.Summary(On(_restorePoint), On(_windowsUpdate), apps, programs, settings, minutes);
        _runButton.Content = $"Executar tudo ({plan.Count})";
        _runButton.IsEnabled = !_busy && plan.Count > 0;
        _nextButton.Visibility = _step < 6 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Save()
    {
        var chosen = new List<string>();
        if (On(_restorePoint)) chosen.Add("rp");
        if (On(_windowsUpdate)) chosen.Add("wu");
        if (On(_clockSync)) chosen.Add("clock");
        chosen.AddRange(_apps.Where(a => On(a.Box)).Select(a => "app:" + a.App.Id));
        chosen.AddRange(_programs.Where(x => On(x.Box)).Select(x => "prog:" + x.Program.Id));
        chosen.AddRange(_tweaks.Where(t => On(t.Box)).Select(t => "tweak:" + t.Tweak.Id));
        var s = AppServices.Settings;
        s.PostInstallChosen = chosen;
        s.PostInstallStep = _step;
        s.PostInstallProfile = _profile.ToString();
        s.Save();
    }

    private void Forget()
    {
        var s = AppServices.Settings;
        s.PostInstallChosen = new();
        s.PostInstallStep = 0;
        s.Save();
    }

    // ---------------------------------------------------------------- execução

    private async Task RunAsync()
    {
        if (_busy) return;
        var operations = Plan().Select(p => p.Operation).ToList();
        if (operations.Count == 0) { SetStatus("Marque pelo menos um item.", "WarnBrush"); return; }
        bool restorePoint = On(_restorePoint);
        if (MessageBox.Show($"Executar {operations.Count} item(ns), um de cada vez?" + (restorePoint ? "\n\nAntes, o programa cria um ponto de restauração." : ""),
                "Pós-formatação", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        Save();
        _busy = true;
        _cts = new CancellationTokenSource();
        Refresh();
        foreach (Button b in _rail.Children) b.IsEnabled = false;
        _nextButton.Content = "Parar";
        _nextButton.Visibility = Visibility.Visible;
        RoutedEventHandler stop = (_, _) => _cts?.Cancel();
        _nextButton.Click += stop;

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Executando", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
        var lines = operations.ToDictionary(o => o, o =>
        {
            var t = new TextBlock { Text = "◻  " + o.Info.Title, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2), Foreground = B("MutedBrush") };
            panel.Children.Add(t);
            return t;
        });
        _host.Content = panel;
        void OnChanged(QueueItem item) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!lines.TryGetValue(item.Operation, out var line)) return;
            string mark = item.State switch { OperationState.Running => "⏳", OperationState.Succeeded or OperationState.RebootRequired => "✔", OperationState.Pending => "◻", OperationState.Skipped => "–", _ => "✖" };
            line.Text = $"{mark}  {item.Operation.Info.Title} — {item.Message}";
            line.Foreground = B(item.State switch { OperationState.Succeeded => "OkBrush", OperationState.Failed or OperationState.Cancelled => "BadBrush", OperationState.Running => "TextBrush", _ => "MutedBrush" });
        }));

        _report.Clear();
        _report.Add($"MB Extreme — pós-formatação em {DateTime.Now:dd/MM/yyyy HH:mm}");
        _report.Add(SystemText());
        _report.Add($"Perfil: {PostInstallPlan.Title(_profile)}");
        OperationQueue.Shared.Changed += OnChanged;
        try
        {
            if (restorePoint)
            {
                SetStatus("Criando um ponto de restauração...");
                var (ok, error) = await Task.Run(() => RestorePointService.TryCreate("MB Extreme - antes da pós-formatação"));
                _report.Add(ok ? "Ponto de restauração criado." : "Ponto de restauração não criado: " + error);
            }
            SetStatus("Executando, um item de cada vez...");
            var token = _cts.Token;
            var results = await Task.Run(() => OperationQueue.Shared.Run(operations, null, token));
            foreach (var r in results) _report.Add($"- {r.Operation.Info.Title}: {r.State} — {r.Message}");
            int failed = results.Count(r => r.State == OperationState.Failed);
            bool reboot = results.Any(r => r.State == OperationState.RebootRequired);
            string path = SaveReport();
            if (!reboot) Forget();
            SetStatus($"Pronto: {results.Count(r => r.State is OperationState.Succeeded or OperationState.RebootRequired)} feito(s), {failed} com erro." +
                      (reboot ? " Reinicie o computador para terminar." : "") + (path.Length > 0 ? " Relatório em " + path : ""), failed == 0 ? "OkBrush" : "WarnBrush");
            if (_endBox.SelectedIndex == 1 && !reboot) MainWindow.Current?.Go("diagnose", autoStart: true);
        }
        catch (InvalidOperationException ex)
        {
            SetStatus(ex.Message, "WarnBrush");
        }
        finally
        {
            OperationQueue.Shared.Changed -= OnChanged;
            _nextButton.Click -= stop;
            _nextButton.Content = "Próxima etapa";
            _busy = false;
            foreach (Button b in _rail.Children) b.IsEnabled = true;
            Refresh();
        }
    }

    private static string SystemText()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string product = key?.GetValue("ProductName") as string ?? "Windows";
            int build = Environment.OSVersion.Version.Build;
            if (build >= 22000) product = product.Replace("Windows 10", "Windows 11");   // o registro ainda diz "10" no 11
            string version = key?.GetValue("DisplayVersion") as string ?? "";
            return $"{product} {version} (build {build}) · {Environment.MachineName} · {Environment.ProcessorCount} núcleos";
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return Environment.OSVersion.VersionString; }
    }

    private string SaveReport()
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"MB Extreme - pós-formatação {DateTime.Now:yyyy-MM-dd HHmm}.txt");
            File.WriteAllLines(path, _report);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    private void OpenUri(string uri)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { SetStatus("Não foi possível abrir: " + ex.Message, "BadBrush"); }
    }
}
