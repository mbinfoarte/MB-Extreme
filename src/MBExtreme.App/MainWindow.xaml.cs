using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Licensing;
using MBExtreme.Core.Tweaks;
using MBExtreme.UI.Pages;

namespace MBExtreme.UI;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();
    private readonly Dictionary<string, UserControl> _inner = new();
    private bool _suppressNav;
    private UpdateController? _updates;
    private string? _current;

    /// <summary>Botão "?" do topo: abre no site o tutorial da tela que está aberta.</summary>
    private void Help_Click(object sender, RoutedEventArgs e) => Tutorials.Open(_current);
    private bool _backing;
    private Stack<string> _history = new();

    public MainWindow()
    {
        InitializeComponent();
        WorkArea.Attach(this);   // maximizada, respeita a barra de tarefas
        SourceInitialized += (_, _) => GlassEffect.Apply(this, WindowFrame, AppServices.Settings.GlassEffect);   // efeito cristal
        SizeChanged += (_, _) => GlassEffect.UpdateRegion(this, WindowFrame);
        BuildMenu();
        Current = this;
        StateChanged += (_, _) => UpdateMaximizeState();
        Loaded += (_, _) =>
        {
            AppServices.Overlay.AttachHotkey(this);
            AppServices.Hotkeys.Attach(this);
            AppServices.Studio.ApplyHotkeys(AppServices.Settings);
        };
        Go("home");
        _updates = new UpdateController(RootGrid, ContentHost);
        _ = new BlackFridayStrip(RootGrid, ContentHost);   // Black Friday: faixa no rodapé só nas datas da campanha
        _ = new VisitorStrip(RootGrid, ContentHost);       // sem conta: faixa "Modo visitante · Criar conta grátis"
        _ = new ServiceStrip(RootGrid, ContentHost);       // atendimento técnico aberto neste PC: faixa com o Finalizar
        ServiceMode.Hook();
        Closed += (_, _) => _updates?.InstallPendingOnExit();   // atualização baixada: instala ao fechar
        AppServices.Videos.Start();   // vídeo novo do canal: aviso no canto e faixa no Painel
        Loaded += async (_, _) => await _updates.CheckAsync();
        ContentRendered += (_, _) => { _ = Task.Delay(1000).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(Controls.AnimClock.MarkReady))); Pages.WhatsNew.ShowOnceAfterUpdate(this); TrialEnd.ShowIfNeeded(this); if (Pages.PostInstallPage.FromIso() is not null) Go("postinstall"); };
        if (AppServices.Boost.Settings.BoostAuto) AppServices.Boost.SetAuto(true);
        AppServices.Games.Start();   // jogos do PC: procura, prepara e avisa os novos
        AppServices.AutoMemory.StartIfEnabled();
        AppServices.Energy.Start();
        Accessibility.ApplyScale(RootGrid, AppServices.Settings.UiScale);
        // Voltar como no navegador: Alt + seta para a esquerda e o botão lateral do mouse
        PreviewKeyDown += (_, e) =>
        {
            // Ctrl + e Ctrl − aumentam e diminuem a interface; Ctrl 0 volta ao normal
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control && !Pages.PeripheralTestPage.Active)
            {
                double? scale = e.Key switch
                {
                    System.Windows.Input.Key.OemPlus or System.Windows.Input.Key.Add => Accessibility.Step(AppServices.Settings.UiScale, +1),
                    System.Windows.Input.Key.OemMinus or System.Windows.Input.Key.Subtract => Accessibility.Step(AppServices.Settings.UiScale, -1),
                    System.Windows.Input.Key.D0 or System.Windows.Input.Key.NumPad0 => 1.0,
                    _ => null,
                };
                if (scale is double s) { SetScale(s); e.Handled = true; return; }
                if (e.Key == System.Windows.Input.Key.F && !(e.OriginalSource is System.Windows.Controls.TextBox))
                {
                    OpenMenuSearch();   // Ctrl + F: busca de ferramentas no menu
                    e.Handled = true;
                    return;
                }
            }
            if (Pages.PeripheralTestPage.Active) return;   // no teste de periféricos essas teclas estão sendo testadas
            if (e.SystemKey == System.Windows.Input.Key.Left && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Alt) { GoBack(); e.Handled = true; }
            else if (e.Key == System.Windows.Input.Key.BrowserBack) { GoBack(); e.Handled = true; }
        };
        PreviewMouseDown += (_, e) => { if (!Pages.PeripheralTestPage.Active && e.ChangedButton == System.Windows.Input.MouseButton.XButton1) { GoBack(); e.Handled = true; } };
        _ = Task.Run(() => MBExtreme.Core.Operations.OperationJournal.Shared.Prune(DateTimeOffset.Now));
        _wasVisitor = AppServices.License.IsVisitor;
        AppServices.License.Changed += (_, _) => Dispatcher.BeginInvoke(new Action(() => { UpdateFooter(); ReopenIfAccountChanged(); _ = AppServices.ProLock.CheckAsync(); }));
        AppServices.License.Start();
        // o plano pode ter vencido com o programa fechado e o PC sem internet: confere depois de dar tempo de atualizar a licença
        _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => { _ = AppServices.ProLock.CheckAsync(); })));
        // backup das configurações na conta: uma vez por dia, em segundo plano (só quando algo mudou)
        _ = Task.Delay(TimeSpan.FromMinutes(2)).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(async () => await Controls.CloudBackupService.AutoAsync())));
        // disponível para suporte enquanto o programa estiver aberto (cada acesso exige o aceite do usuário)
        if (AppServices.Settings.RemoteAutoListen && AppServices.License.Config.ServerUrl.Length > 0) _ = AppServices.RemoteSupport.StartAsync();
        _ = AppServices.Fans.StartIfConfiguredAsync();
        // perfis por jogo: cache do disco já, versão nova do servidor em segundo plano; e desfaz perfis que ficaram ligados
        _ = Task.Run(async () =>
        {
            MBExtreme.Core.Games.GameTitleSync.LoadCache();
            BoostController.RestoreStaleSessions();
            await MBExtreme.Core.Games.GameTitleSync.RefreshAsync(AppServices.Web, MBExtreme.Core.AppInfo.FirebaseProjectId, MBExtreme.Core.AppInfo.FirestoreDatabaseId);
        });
        UpdateFooter();
        VersionText.Text = VersionLabel;
        VersionButton.ToolTip = VersionTip;
        Loaded += (_, _) => SetupTrayAndWidget();
        if (App.StartInTray)
        {
            // aberto pelo Windows ao entrar: só a bandeja (e a barra flutuante, se ligada)
            ShowInTaskbar = false;
            WindowState = WindowState.Minimized;
            Loaded += (_, _) => { Hide(); ShowInTaskbar = true; WindowState = WindowState.Normal; };
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    /// <summary>Muda a escala da interface e guarda.</summary>
    internal void SetScale(double scale)
    {
        AppServices.Settings.UiScale = scale;
        AppServices.Settings.Save();
        Accessibility.ApplyScale(RootGrid, scale);
    }

    /// <summary>Alguém abriu o programa de novo: traz esta janela para frente em vez de abrir outra.</summary>
    private Widget.TrayPanel? _panel;

    /// <summary>Abre (ou fecha) o painel MB ao lado do relógio.</summary>
    internal void ShowTrayPanel()
    {
        if (_panel is not null) { _panel.Close(); return; }
        _panel = new Widget.TrayPanel((key, auto) => { ShowFromTray(); Go(key, auto); }, ShowFromTray);
        _panel.Closed += (_, _) => _panel = null;
        _panel.Show();
        _panel.Activate();
    }

    /// <summary>Executa uma ação pedida de fora (botão direito do Windows).</summary>
    internal async void RunAction(MBExtreme.Core.Windows.ShellAction action, string? path)
    {
        if (action.Key == "modojogo")
        {
            if (AppServices.Boost.IsActive) await AppServices.Boost.DeactivateAsync();
            else await AppServices.Boost.ActivateNowAsync();
            ShowTrayPanel();
            return;
        }
        ShowFromTray();
        Go(action.Page, action.AutoStart);
        if (path is not null) SetStatusText($"{action.Title}: {path}");
    }

    private void SetStatusText(string text)
    {
        if (_inner.Values.OfType<Pages.ToolPageBase>().FirstOrDefault(p => p.IsVisible) is { } page) page.ShowStatus(text);
    }

    internal void ActivateFromOther()
    {
        if (App.TakeQueuedAction() is { } queued) { RunAction(queued.Action, queued.Path); return; }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true;   // truque comum do WPF para vencer a regra do Windows de não roubar o foco
        Topmost = false;
        Focus();
    }

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        _userClose = true;
        Close();
    }

    private TrayIcon? _tray;
    private Widget.FloatingWidget? _widget;
    private bool _reallyExit;
    /// <summary>Foi a pessoa que fechou (X, Alt+F4 ou a barra de tarefas), e não o Windows desligando ou o programa reiniciando: só aí pergunta.</summary>
    private bool _userClose;

    /// <summary>Liga a bandeja e o widget (chamado uma vez, ao abrir).</summary>
    private void SetupTrayAndWidget()
    {
        _tray = new TrayIcon(this, ShowFromTray, ToggleWidget, () => AppServices.Settings.WidgetEnabled, ExitApp, ShowTrayPanel);
        SetupNotices();
        StartupNotice();
        // funcionam também com o programa só na bandeja
        SupportPresence.Start();
        PcMessagesWatch.Start();
        CheckAdminAsync();
        if (AppServices.Settings.WidgetEnabled) ShowWidget();
        // botão direito do Windows ligado: regrava (o caminho do programa pode ter mudado numa atualização)
        if (AppServices.Settings.ShellMenuEnabled && Environment.ProcessPath is { } exe)
        {
            try { MBExtreme.Core.Windows.ShellActions.Install(exe); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { }
        }
        if (App.PendingAction is { } pending) { App.PendingAction = null; RunAction(pending.Action, pending.Path); }
        Closing += MainWindow_Closing;
        System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle())?.AddHook((IntPtr _, int msg, IntPtr w, IntPtr _, ref bool _) =>
        {
            const int SysCommand = 0x0112, ScClose = 0xF060;
            if (msg == SysCommand && ((int)w.ToInt64() & 0xFFF0) == ScClose) _userClose = true;
            return IntPtr.Zero;
        });
        Closed += (_, _) => { _tray?.Dispose(); _widget?.Close(); };
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // X com "ir para a bandeja": esconde em vez de fechar (a não ser que seja "Sair" de verdade)
        if (_reallyExit) return;
        var s = AppServices.Settings;
        bool tray = s.MinimizeToTray, byUser = _userClose;
        _userClose = false;
        if (byUser && !s.CloseChoiceMade)
        {
            // primeira vez no X: pergunta (e lembra, se a pessoa deixar marcado)
            var ask = new Pages.CloseDialog(this);
            ask.ShowDialog();
            if (ask.Choice is not { } choice) { e.Cancel = true; return; }   // fechou a pergunta: não faz nada
            tray = choice == Pages.CloseChoice.Tray;
            if (ask.Remember) { s.MinimizeToTray = tray; s.CloseChoiceMade = true; s.Save(); }
        }
        if (!tray) return;
        e.Cancel = true;
        Hide();
    }

    internal void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
    }

    /// <summary>Clique num aviso do canto da tela: traz a janela e abre a tela.</summary>
    internal void OpenFromToast(string key)
    {
        ShowFromTray();
        OpenFromMenu(key);
    }

    /// <summary>Liga/desliga o widget pela tela de Acessibilidade.</summary>
    internal void SetWidget(bool on)
    {
        AppServices.Settings.WidgetEnabled = on;
        AppServices.Settings.Save();
        if (on) ShowWidget();
        else { _widget?.Close(); _widget = null; }
    }

    private void ToggleWidget()
    {
        if (_widget is not null) { AppServices.Settings.WidgetEnabled = false; AppServices.Settings.Save(); _widget.Close(); _widget = null; }
        else { AppServices.Settings.WidgetEnabled = true; AppServices.Settings.Save(); ShowWidget(); }
    }

    private void ShowWidget()
    {
        if (_widget is not null) { _widget.Activate(); return; }
        _widget = new Widget.FloatingWidget(ShowFromTray);
        _widget.Closed += (_, _) => _widget = null;
        _widget.Show();
    }

    private void ExitApp()
    {
        _reallyExit = true;
        Close();
        Application.Current.Shutdown();
    }

    /// <summary>Maximizada, a janela sem moldura ultrapassa a tela pela borda de redimensionamento: compensa com margem e troca o ícone.</summary>
    private void UpdateMaximizeState()
    {
        bool maximized = WindowState == WindowState.Maximized;
        // o tamanho maximizado já vem certo do Windows (WorkArea): sem margem extra, senão sobra uma faixa
        WindowFrame.Margin = new Thickness(0);
        WindowFrame.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(22);
        GlassSheen.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(21);
        GlassEffect.UpdateRegion(this, WindowFrame);
        MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = maximized ? "Restaurar" : "Maximizar";
    }

    /// <summary>Liga ou desliga o efeito cristal (tela Acessibilidade).</summary>
    internal void SetGlass(bool on) => GlassEffect.Apply(this, WindowFrame, on);

    /// <summary>Janela principal, para as páginas pedirem navegação (ex.: o painel abre a limpeza).</summary>
    internal static MainWindow? Current { get; private set; }

    /// <summary>Abre a Central de Rede em "Ping e rotas", já com o destino.</summary>
    internal void OpenRoute(string host)
    {
        Go("netanalyzer");
        if (_inner.TryGetValue("netcenter", out var net) && net is NetCenterPage center) center.OpenRoute(host);
    }

    /// <summary>Abre uma página pelo nome e destaca o módulo dela no menu lateral.</summary>
    internal void Go(string key, bool autoStart = false, bool deep = false)
    {
        if (NavigationMap.MovedTo.TryGetValue(key, out string? moved)) key = moved;
        string? sideKey = key == "home" ? "home" : NavigationMap.SideKeyOf(key);

        _suppressNav = true;
        foreach (var radio in NavRadios())
            radio.IsChecked = (string?)radio.Tag == sideKey;
        SyncMenu(sideKey, key);
        string? padSection = NavigationMap.PadSectionOf(key);
        foreach (var (k, radio) in _padSections) radio.IsChecked = k == padSection;
        _suppressNav = false;

        // ferramenta de rede: abre a Central de Rede na seção dela
        if (NavigationMap.NetCenterSections.TryGetValue(key, out string? netSection))
        {
            ShowPage("netcenter");
            if (_inner.TryGetValue("netcenter", out var net) && net is NetCenterPage center) center.Open(netSection);
            return;
        }

        // ferramenta que fica numa tela de abas: abre a tela e escolhe a aba
        UserControl? inner = null;
        var path = NavigationMap.HubPath(key);
        if (path.Count > 0)
        {
            // abre a tela de fora e desce aba por aba (ex.: Otimizar › Limpeza › Memória)
            ShowPage(path[0]);
            _inner.TryGetValue(path[0], out var page);
            for (int i = 0; i < path.Count && page is TabsPage tabs; i++)
                page = tabs.Select(i + 1 < path.Count ? path[i + 1] : key);
            inner = page;
        }
        else
        {
            ShowPage(key);
            _inner.TryGetValue(key, out inner);
        }

        if (autoStart && inner is not null)
        {
            if (inner is CleanupPage cleanup) cleanup.StartScan();
            else if (inner is DiagnosticPage diagnose) _ = deep ? diagnose.StartDeepAsync() : diagnose.StartAsync();
        }
    }

    private readonly Dictionary<MenuArea, (RadioButton Rail, StackPanel Items)> _areas = new();
    private readonly Dictionary<string, RadioButton> _railPages = new();
    private RadioButton? _railSearch;
    private MenuArea? _area;
    private bool _finding;
    /// <summary>Itens e títulos da área Conta que só o administrador vê.</summary>
    private readonly List<UIElement> _adminNav = new();
    private TextBlock? _noticeCount;

    /// <summary>
    /// Menu em duas partes: o trilho (áreas, sempre no mesmo lugar) e a coluna com os módulos da área escolhida.
    /// Clicar numa área volta no último módulo usado nela. A coluna some no Painel e no Ao vivo.
    /// </summary>
    private void BuildMenu()
    {
        _railSearch = AddRail(RailPanel, "Buscar", "\uE721", "Buscar qualquer ferramenta (Ctrl + F)", () => { if (_finding) CloseMenuSearch(); else OpenMenuSearch(); });
        foreach (var item in NavigationMap.Sidebar[0].Items)
        {
            string key = item.Key;
            _railPages[key] = AddRail(RailPanel, item.Title, item.Icon, item.Title, () => OpenFromMenu(key));
        }
        foreach (var area in NavigationMap.Areas)
        {
            var a = area;
            var items = new StackPanel { Visibility = Visibility.Collapsed };
            string group = "";
            foreach (var item in area.Items)
            {
                if (item.Group != group)
                {
                    group = item.Group;
                    var title = new TextBlock { Text = group, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(11, items.Children.Count == 0 ? 0 : 8, 8, 3), Foreground = (Brush)FindResource("MutedBrush") };
                    if (NavigationMap.IsAdmin(item.Key)) HideUntilAdmin(title);
                    items.Children.Add(title);
                }
                // área com muitos itens: linhas mais juntas, para caber sem rolar
                AddNavItem(items, item.Key, item.Title, item.Icon, area.Items.Count > 8 ? 6 : 9);
                if (item.Key == "netcenter") items.Children.Add(NetSections());
                if (item.Key == "hub-control") items.Children.Add(PadSectionsPanel());
            }
            NavPanel.Children.Add(items);
            // a Conta usa o botão com a foto, no pé do trilho
            bool account = area == NavigationMap.Areas[^1];
            _areas[area] = (AddRail(account ? new StackPanel() : RailPanel, area.Short, area.Icon, area.Title, () => OpenArea(a)), items);
        }
        RailPanel.Children.Add(new Border { Height = 1, Margin = new Thickness(18, 6, 18, 6), Background = (Brush)FindResource("BorderBrush") });
        foreach (var item in NavigationMap.RailLinks)
        {
            string key = item.Key;
            _railPages[key] = AddRail(RailPanel, item.Title, item.Icon, item.Title, () => OpenFromMenu(key));
        }
        SyncMenu("home", "home");
    }

    private readonly Dictionary<string, (RadioButton Radio, TextBlock Lock)> _netSections = new();
    private bool _netSeen;

    /// <summary>As seções da Central de Rede, recuadas logo abaixo dela na coluna.</summary>
    private StackPanel NetSections()
    {
        var panel = new StackPanel { Margin = new Thickness(26, 0, 0, 6) };
        foreach (var (key, title) in MBExtreme.Core.NetDiag.NetCenterMenu.Sections)
        {
            string k = key;
            var row = new DockPanel();
            var locked = new TextBlock { Text = "\uE72E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = IconActive };
            DockPanel.SetDock(locked, Dock.Right);
            row.Children.Add(locked);
            row.Children.Add(new TextBlock { Text = title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            var radio = new RadioButton { GroupName = "net-sections", Style = (Style)FindResource("SideItem"), Padding = new Thickness(10, 6, 6, 6), Content = row, ToolTip = title };
            System.Windows.Automation.AutomationProperties.SetName(radio, title);
            radio.Click += (_, _) =>
            {
                OpenFromMenu("netcenter");
                if (_inner.TryGetValue("netcenter", out var net) && net is NetCenterPage center) center.Open(k);
            };
            _netSections[key] = (radio, locked);
            panel.Children.Add(radio);
        }
        PaintNetLocks();
        return panel;
    }

    private readonly Dictionary<string, RadioButton> _padSections = new();

    /// <summary>As telas do Controle que ficam recuadas logo abaixo dele na coluna.</summary>
    private StackPanel PadSectionsPanel()
    {
        var panel = new StackPanel { Margin = new Thickness(26, 0, 0, 6) };
        foreach (var (key, title) in NavigationMap.PadSections)
        {
            string k = key;
            var radio = new RadioButton
            {
                GroupName = "pad-sections", Style = (Style)FindResource("SideItem"), Padding = new Thickness(10, 6, 6, 6), ToolTip = title,
                Content = new TextBlock { Text = title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
            };
            System.Windows.Automation.AutomationProperties.SetName(radio, title);
            radio.Click += (_, _) => OpenFromMenu(k);
            _padSections[key] = radio;
            panel.Children.Add(radio);
        }
        return panel;
    }

    private void PaintNetLocks()
    {
        foreach (var (key, (_, locked)) in _netSections)
            locked.Visibility = MBExtreme.Core.Licensing.NetCenterAccess.Allows(AppServices.License.EffectivePlan, MBExtreme.Core.Licensing.NetCenterAccess.SectionPlan(key)) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>A Central de Rede mudou de seção (ou acabou de medir): acende o item da coluna e atualiza o quadro da rede no pé dela.</summary>
    internal void NetSectionShown(string section, MBExtreme.Core.NetDiag.NetIface? net)
    {
        PaintNetLocks();
        foreach (var (key, (radio, _)) in _netSections) radio.IsChecked = key == section;
        _netSeen = true;
        NetBoxTitle.Text = net is null ? "Rede: não testada" : net.Up ? "Rede: conectada" : "Rede: desligada";
        NetBoxTitle.Foreground = (Brush)FindResource(net is { Up: true } ? "OkBrush" : "WarnBrush");
        NetBoxText.Visibility = net is null ? Visibility.Collapsed : Visibility.Visible;
        if (net is not null)
            NetBoxText.Text = "IP: " + string.Join(", ", net.Ipv4.Take(1)) + "\nRoteador: " + string.Join(", ", net.Gateways.Take(1)) + "\nDNS: " + string.Join(" / ", net.Dns.Take(2));
        if (_area?.Items.Any(i => i.Key == "netcenter") == true && !_finding) NetBox.Visibility = Visibility.Visible;
    }

    private RadioButton AddRail(Panel host, string label, string glyph, string tip, Action open)
    {
        var content = new StackPanel();
        var icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 19, HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = label, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
        var button = new RadioButton { GroupName = "rail", Style = (Style)FindResource("RailItem"), Content = content, ToolTip = tip };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        button.MouseEnter += (_, _) => Motion.Pop(icon);
        // Click, e não Checked: clicar de novo na área acesa também precisa funcionar, e acender por código não pode abrir tela
        button.Click += (_, _) => open();
        host.Children.Add(button);
        return button;
    }

    /// <summary>Abre um módulo a partir do menu: começa um caminho novo para o botão Voltar.</summary>
    private void OpenFromMenu(string key)
    {
        _history.Clear();
        Go(key);
    }

    private void OpenArea(MenuArea area)
    {
        // já está nesta área: só fecha a busca, sem sair da tela aberta
        if (_area == area && _current is not null && NavigationMap.AreaOf(NavigationMap.SideKeyOf(_current)) == area) { CloseMenuSearch(); return; }
        string key = area.Items[0].Key;
        // Jogos abre sempre na Biblioteca; as outras áreas voltam no último módulo usado
        if (area.Title != "Jogos" && AppServices.Settings.MenuLast.TryGetValue(area.Title, out string? last)
            && _areas[area].Items.Children.OfType<RadioButton>().Any(r => (string?)r.Tag == last && r.Visibility == Visibility.Visible)) key = last;
        OpenFromMenu(key);
    }

    /// <summary>Acerta o trilho e a coluna com a tela aberta. Telas fora do menu (ex.: Todas as ferramentas) deixam o menu como estava.</summary>
    private void SyncMenu(string? sideKey, string page)
    {
        _finding = false;
        if (sideKey is not null)
        {
            _area = NavigationMap.AreaOf(sideKey);
            if (_area is not null && (!AppServices.Settings.MenuLast.TryGetValue(_area.Title, out string? last) || last != sideKey))
            {
                AppServices.Settings.MenuLast[_area.Title] = sideKey;
                AppServices.Settings.Save();
            }
        }
        PaintMenu(sideKey);
    }

    private void PaintMenu(string? sideKey)
    {
        _railSearch!.IsChecked = _finding;
        foreach (var (key, rail) in _railPages) rail.IsChecked = !_finding && _area is null && (sideKey is null ? rail.IsChecked == true : sideKey == key);
        foreach (var (area, (rail, items)) in _areas)
        {
            bool on = _area == area;
            rail.IsChecked = on && !_finding;
            items.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        if (sideKey != "netcenter") foreach (var (_, (radio, _)) in _netSections) radio.IsChecked = false;
        NetBox.Visibility = !_finding && _netSeen && _area?.Items.Any(i => i.Key == "netcenter") == true ? Visibility.Visible : Visibility.Collapsed;
        AccountRing.BorderBrush = _area == NavigationMap.Areas[^1] && !_finding ? (Brush)FindResource("AccentBrush") : Brushes.Transparent;
        ColumnTitle.Text = _finding ? "Buscar" : _area?.Title ?? "";
        SearchBox.Visibility = SearchResults.Visibility = _finding ? Visibility.Visible : Visibility.Collapsed;
        NavPanel.Visibility = _finding ? Visibility.Collapsed : Visibility.Visible;
        bool show = _finding || _area is not null;
        if (show && MenuColumn.Visibility != Visibility.Visible) { MenuColumn.Visibility = Visibility.Visible; Motion.Enter(MenuColumn, fromY: 0); }
        else if (!show) MenuColumn.Visibility = Visibility.Collapsed;
    }

    // ---------------------------------------------------------------- busca no menu

    private void OpenMenuSearch()
    {
        _finding = true;
        NavSearch.Text = "";
        FillSearch();
        PaintMenu(_current is null ? "home" : NavigationMap.SideKeyOf(_current));
        // o campo acabou de aparecer: o foco só entra depois que a tela se arruma
        Dispatcher.BeginInvoke(new Action(() => { NavSearch.Focus(); NavSearch.SelectAll(); }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void CloseMenuSearch()
    {
        _finding = false;
        PaintMenu(_current is null ? "home" : NavigationMap.SideKeyOf(_current));
    }

    private void NavSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => FillSearch();

    private void FillSearch()
    {
        string query = NavSearch.Text;
        NavSearchHint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var results = NavigationMap.Search(query);
        bool searching = query.Trim().Length >= 2;
        SearchResults.Children.Clear();
        if (!searching)
        {
            SearchResults.Children.Add(new TextBlock { Text = "Escreva o que procura, por exemplo: limpeza, DNS ou ventoinha.", FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4, 8, 4), Foreground = (Brush)FindResource("MutedBrush") });
            return;
        }
        if (results.Count == 0)
        {
            SearchResults.Children.Add(new TextBlock { Text = "Nada encontrado. Tente outra palavra (ex.: ventoinha, DNS, BIOS).", FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4, 8, 4), Foreground = (Brush)FindResource("MutedBrush") });
            return;
        }
        foreach (var (tile, module) in results)
        {
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = tile.Title, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = module.Title, FontSize = 10, Foreground = (Brush)FindResource("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
            var row = new DockPanel();
            var icon = new TextBlock { Text = tile.Icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(text);
            var button = new Button { Content = row, Style = (Style)FindResource("SideFooterButton"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 2), Tag = tile.Key, ToolTip = tile.Description };
            System.Windows.Automation.AutomationProperties.SetName(button, tile.Title);
            button.Click += (_, _) => OpenSearchResult(tile.Key);
            SearchResults.Children.Add(button);
        }
    }

    private void NavSearch_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { if (NavSearch.Text.Length > 0) NavSearch.Text = ""; else CloseMenuSearch(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Enter && SearchResults.Children.OfType<Button>().FirstOrDefault() is { Tag: string key })
        {
            OpenSearchResult(key);
            e.Handled = true;
        }
    }

    private void OpenSearchResult(string key)
    {
        Go(key);
    }

    private static readonly Brush IconIdle = new SolidColorBrush(Color.FromRgb(0xA3, 0xA3, 0xAD));
    private static readonly Brush IconActive = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));

    private void AddNavItem(Panel host, string key, string title, string glyph, double pad)
    {
        var content = new DockPanel();
        var icon = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            FontSize = 19,   // do mesmo tamanho dos ícones do trilho
            Text = glyph,
            Width = 24,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = IconIdle,
        };
        content.Children.Add(icon);
        content.Children.Add(new TextBlock
        {
            Text = title,
            Margin = new Thickness(10, 0, 0, 0),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var radio = new RadioButton
        {
            Tag = key,
            GroupName = "nav",
            Style = (Style)FindResource("SideItem"),
            Padding = new Thickness(10, pad, 8, pad), ToolTip = title,
            Content = content,
        };
        System.Windows.Automation.AutomationProperties.SetName(radio, title);
        radio.MouseEnter += (_, _) => Motion.Pop(icon);
        Controls.MouseGlow.Attach(radio);   // brilho que acompanha o mouse
        radio.Checked += (_, _) => { icon.Foreground = IconActive; Motion.Pop(icon); };
        radio.Unchecked += (_, _) => icon.Foreground = IconIdle;
        radio.Checked += Nav_Checked;
        if (NavigationMap.IsAdmin(key)) HideUntilAdmin(radio);
        if (key == "adm-notices")
        {
            _noticeCount = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brushes.Black };
            var badge = new Border { Background = IconActive, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = _noticeCount, Visibility = Visibility.Collapsed };
            DockPanel.SetDock(badge, Dock.Right);
            content.Children.Insert(0, badge);
        }
        host.Children.Add(radio);
    }

    /// <summary>Aparece só depois que o servidor confirma a conta.</summary>
    private void HideUntilAdmin(UIElement item) { item.Visibility = Visibility.Collapsed; _adminNav.Add(item); }

    /// <summary>Número amarelo ao lado de Notificações.</summary>
    internal void ShowNoticeCount(int count)
    {
        if (_noticeCount?.Parent is not Border badge) return;
        _noticeCount.Text = count > 99 ? "99+" : count.ToString();
        badge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Mostra as telas do administrador na área Conta só para a conta de administrador. Quem decide é o servidor (a mesma chamada da lista do
    /// Suporte ao vivo responde vazio para as outras contas). Sem internet ou sem conta: continuam escondidas.
    /// </summary>
    internal async void CheckAdminAsync()
    {
        if (!Controls.InviteApi.Ready) { ShowAdmin(false); return; }
        try
        {
            var list = await Controls.InviteApi.Client.AdminSupportListAsync(Controls.InviteApi.License, Controls.InviteApi.Device);
            ShowAdmin(list is not null);
        }
        catch (MBExtreme.Core.Licensing.LicenseNetworkException) { /* sem internet: tenta de novo na próxima abertura */ }
    }

    private void ShowAdmin(bool admin)
    {
        foreach (var item in _adminNav) item.Visibility = admin ? Visibility.Visible : Visibility.Collapsed;
        if (admin) AdminPulse.Start(); else AdminPulse.Stop();
    }

    private void FontSize_Click(object sender, RoutedEventArgs e) => Go("a11y");

    private void CheckUpdate_Click(object sender, RoutedEventArgs e) => CheckForUpdates();

    /// <summary>Procura atualização e sempre responde (rodapé do menu e tela Sobre).</summary>
    internal async void CheckForUpdates()
    {
        if (_updates is null) return;
        VersionText.Text = "  Procurando...";
        var result = await _updates.CheckNowAsync();
        VersionText.Text = VersionLabel;
        _updates.ShowCheckResult(this, result);
    }

    /// <summary>Texto curto no rodapé; a versão completa fica na dica do botão e na tela Sobre.</summary>
    private const string VersionLabel = "  Verificar atualização";

    private static string VersionTip =>
        $"Versão {MBExtreme.Core.AppInfo.Version} · compilação {MBExtreme.Core.Update.AppUpdates.CurrentBuild()}. Clique para procurar uma versão nova.";

    private IEnumerable<RadioButton> NavRadios() => NavPanel.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<RadioButton>());

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        // O evento dispara durante o carregamento do XAML, antes de ContentHost existir.
        if (_suppressNav || ContentHost is null) return;
        if (sender is RadioButton { Tag: string key })
        {
            _history.Clear(); // clicar no menu lateral começa um caminho novo
            SyncMenu(key, key);
            ShowPage(key);
        }
    }

    /// <summary>Nome de uma tela para o botão Voltar.</summary>
    internal static string LabelOf(string key) =>
        key == "home" ? "Painel" : key == "alltools" ? "Todas as ferramentas" : NavigationMap.Modules.FirstOrDefault(m => m.Key == key)?.Title ?? NavigationMap.TileOf(key)?.Title
            ?? NavigationMap.Sidebar.SelectMany(s => s.Items).FirstOrDefault(i => i.Key == key)?.Title ?? "Voltar";

    /// <summary>Volta para a tela de onde o usuário veio (o Início, se ele chegou por lá; senão, o módulo da página).</summary>
    /// <summary>Monta a página de novo (ex.: depois de carregar um perfil do Estúdio) e mostra uma mensagem nela.</summary>
    internal void Reopen(string key, string? message = null)
    {
        _pages.Remove(key);
        _inner.Remove(key);
        foreach (var module in NavigationMap.Modules.Where(m => m.Tiles.Count == 1 && m.Tiles[0].Key == key)) _pages.Remove(module.Key);
        bool backing = _backing;
        _backing = true;   // não empilha a mesma página no histórico
        try { ShowPage(_current ?? key); }
        finally { _backing = backing; }
        if (message is not null && _inner.TryGetValue(key, out var inner) && inner is MBExtreme.UI.Pages.ToolPageBase page)
            page.Dispatcher.BeginInvoke(new Action(() => page.ShowStatus(message, "OkBrush")), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    internal void GoBack()
    {
        string target = _history.Count > 0 ? _history.Pop() : (_current is null ? "home" : NavigationMap.ModuleOf(_current)?.Key ?? "home");
        if (target == _current) target = "home";
        _backing = true;
        try { Go(target); }
        finally { _backing = false; }
    }

    /// <summary>Destino do botão Voltar na tela atual (para o rótulo).</summary>
    private string BackTarget(string key) =>
        _history.Count > 0 ? _history.Peek() : NavigationMap.ModuleOf(key)?.Key ?? "home";

    /// <summary>Atualiza o cartão do cliente: foto, nome, plano, dias restantes e o botão de ativar ou renovar.</summary>
    private bool _wasVisitor;

    /// <summary>Entrou (ou saiu) da conta: as telas com cadeado do modo visitante são refeitas e a tela atual abre de novo.</summary>
    private void ReopenIfAccountChanged()
    {
        bool visitor = AppServices.License.IsVisitor;
        if (visitor == _wasVisitor) return;
        _wasVisitor = visitor;
        _pages.Clear();
        _inner.Clear();
        _backing = true;
        try { Go(_current ?? "home"); }
        finally { _backing = false; }
    }

    internal void UpdateFooter()
    {
        var license = AppServices.License;
        var info = LicenseProfile.Describe(license.Status, license.Config, DateTimeOffset.UtcNow, Environment.UserName);
        CustomerName.Text = info.Name;
        CustomerPlan.Text = info.PlanText;
        CustomerPlan.Foreground = (Brush)FindResource(info.Level switch
        {
            ProfileLevel.Ok => "OkBrush", ProfileLevel.Warn => "WarnBrush", ProfileLevel.Bad => "BadBrush", _ => "MutedBrush",
        });
        // no trilho estreito o texto quebra em duas linhas
        ActivateButton.Content = new TextBlock { Text = info.ActionText, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        // selo "Licença: Grátis" enquanto não houver assinatura Pro ativa
        FreeBadge.Visibility = MBExtreme.Core.Licensing.LicenseExpiry.IsPro(license.Status) ? Visibility.Collapsed : Visibility.Visible;
        // com a licença aplicada: durante o teste, a contagem; depois, "Grátis"
        license.RefreshTrial();
        BadgeText.Text = license.IsVisitor ? " Modo visitante"
            : license.Config.Enforce && !MBExtreme.Core.Licensing.LicenseExpiry.IsPro(license.Status) && license.Trial.Active
            ? $" Teste Pro: {license.Trial.LeftText}"
            : " Licença: Grátis";
        System.Windows.Automation.AutomationProperties.SetName(FreeBadge, BadgeText.Text.Trim());
        ActivateButton.Visibility = info.ShowAction ? Visibility.Visible : Visibility.Collapsed;

        var photo = AccountPhoto.Current();
        if (photo is not null)
        {
            AvatarBorder.Background = RailAvatar.Background = new ImageBrush(photo) { Stretch = Stretch.UniformToFill };
            AvatarInitials.Visibility = RailInitials.Visibility = Visibility.Collapsed;
        }
        else
        {
            AvatarBorder.Background = RailAvatar.Background = (Brush)FindResource("AccentBrush");
            AvatarInitials.Text = RailInitials.Text = info.Initials;
            AvatarInitials.Visibility = RailInitials.Visibility = Visibility.Visible;
        }
    }

    private void Profile_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => Go("license");

    private void Account_Click(object sender, RoutedEventArgs e) => OpenArea(NavigationMap.Areas[^1]);

    private void Activate_Click(object sender, RoutedEventArgs e)
    {
        // sem conta: já abre o login (teste grátis); com conta: a tela de licença (planos)
        if (AppServices.License.Status.Payload is null && AppServices.License.Config.Configured) Pages.LicensePage.LoginOnOpen = true;
        Go("license");
    }

    private void ShowPage(string key)
    {
        if (!_backing && _current is not null && _current != key)
        {
            _history.Push(_current);
            while (_history.Count > 30) _history = new Stack<string>(_history.Reverse().Skip(1)); // guarda só os últimos
        }
        _current = key;
        if (key == "home") _history.Clear();

        // recurso do plano Pro sem licença válida: mostra o aviso no lugar da página (nunca com a aplicação desligada)
        if (!AppServices.License.IsAllowed(key))
        {
            ContentHost.Content = new UpgradePage(NavigationMap.TileOf(key)?.Title ?? "Plano Pro", key);
            return;
        }

        if (!_pages.TryGetValue(key, out var page))
        {
            page = Create(key);
            _pages[key] = page;
        }

        bool changed = !ReferenceEquals(ContentHost.Content, page);
        ContentHost.Content = page;
        if (changed) Motion.Enter(page, fromY: 14);
        if (page is SubPageHost host)
        {
            string target = BackTarget(key);
            host.SetBack(LabelOf(target), GoBack);
        }
    }

    private UserControl Create(string key)
    {
        if (key == "home") return new DashboardPage();
        if (key == "live") return new DashboardPage(live: true);
        if (key == "alltools") return new AllToolsPage(k => Go(k));

        var module = NavigationMap.Modules.FirstOrDefault(m => m.Key == key);
        if (module is not null && module.Tiles.Count == 1)
        {
            // módulo de uma página só (Gravação e transmissão): abre direto, sem a tela de atalhos
            var only = CreateInner(module.Tiles[0].Key, module.Tiles[0]);
            _inner[module.Tiles[0].Key] = only;
            return only;
        }

        if (module is not null) return new ModuleHubPage(module, k => Go(k));

        var tile = NavigationMap.TileOf(key);
        var owner = NavigationMap.ModuleOf(key);
        var inner = CreateInner(key, tile);
        _inner[key] = inner;
        // o que está no menu lateral abre direto, sem a barra de voltar: o menu já fica ao lado
        return tile is null || owner is null || NavigationMap.SideKeyOf(key) == key ? inner : new SubPageHost(owner, tile, inner, k => Go(k));
    }

    /// <summary>Tela de abas (Limpeza, Dispositivos e discos...): cada aba é a ferramenta de sempre.</summary>
    private static TabsPage CreateHub(string key) => new(key == "hub-clean" ? TurboStrip.Build() : null, NavigationMap.HubOf(key) is not null, key,
        NavigationMap.Hubs[key].Select(t => (t.Title, t.Key, (Func<UserControl>)(() => CreateInner(t.Key, NavigationMap.TileOf(t.Key))))).ToArray());

    internal static UserControl CreateInner(string key, Tile? tile) => NavigationMap.Hubs.ContainsKey(key) ? CreateHub(key) : key switch
    {
        "cleanup" => new CleanupPage(),
        "memory" => new MemoryXrayPage(),   // Raio-X da memória (a limpeza de cache antiga ficou dentro dele)
        "dns" => new DnsPage(),
        "debloat" => new DebloatPage(),
        "sysinfo" => new SystemInfoPage(),
        "bench" => new BenchmarkPage(),
        "stress" => new StressPage(),
        "gamefps" or "fps" or "bottleneck" => new GameFpsPage(),   // Desempenho: medir, gargalo e FPS no jogo numa tela só
        "record" => new StudioPage(),
        "shorts" => new ShortsPage(),
        "storage" => new DisksPage(actions: true),   // antiga aba "Saúde, desfragmentar e TRIM": hoje é Meus discos
        "netanalyzer" => new NetAnalyzerPage(),
        "devices" => new DevicesPage(),
        "ghosts" => new GhostDevicesPage(),
        "gamesettings" => new GameSettingsPage(),
        "software" => new SoftwareHubPage(),
        "drivers" => new DriversPage(),
        "programs-install" => new InstallAppsPage(),
        "programs-installed" => new ProgramsPage(),
        "uninstaller" => new ProgramsPage(startWithInventory: true),
        "services" => new ServicesPage(),
        "mbc-overview" => new MbOverviewPage(),
        "mbc-emu" => new MbEmulationPage(),
        "mbc-kbm" => new MbKbmPage(),
        "mouse-aim" => new MouseAimPage(),
        "mbc-light" => new MbLightPage(),
        "mbc-tune" => new MbTunePage(),
        "pad-info" => new PadInfoPage(),
        "pad-analyzer" => new PadAnalyzerPage(),
        "service" => new ServicePage(),
        "netcenter" => new NetCenterPage(),
        "adm-pcs" => new AdminPcsPage(),
        "adm-service" => new AdminSessionsPage(),
        "adm-notices" => new AdminNoticesPage(),
        "adm-customers" => new AdminCustomersPage(),
        "adm-keys" => new AdminKeysPage(),
        "adm-messages" => new AdminMessagesPage(),
        "adm-feedback" => new AdminFeedbackPage(),
        "adm-affiliates" => new AdminAffiliatesPage(),
        "adm-overview" => new AdminOverviewPage(),
        "adm-sponsors" or "adm-games" or "adm-settings" => new AdminOnSitePage(key),
        "mbc-perf" => new PadPerfPage(),
        "pad-overclock" => new PadOverclockPage(),
        "pad-drivers" => new PadDriversPage(),
        "pad-profiles" => new PadProfilesPage(),
        "win11" => new Win11Page(),
        "diskmap" => new DiskMapPage(),
        "restorepoints" => new RestorePointsPage(),
        "formatbackup" => new FormatBackupPage(),
        "iso-create" => new CreateIsoPage(),
        "reinstall" => new ReinstallPage(),
        "fakecheck" => new FakeCapacityPage(),
        "about" => new AboutPage(),
        "tweaks-all" => new TweaksPage("Otimizações",
            "Todos os ajustes do Windows num lugar só.",
            TweakCategory.Performance, TweakCategory.Gaming, TweakCategory.Visual, TweakCategory.Privacy, TweakCategory.Network,
            TweakCategory.Storage, TweakCategory.Boot, TweakCategory.Peripherals),
        "hardware" => new HardwarePage(),
        "bios" => new BiosPage(),
        "recipe" => new RecipePage(),
        "monitor" => new LiveMonitorPage(),
        "compare" => new ComparePage(),
        "profiles" => new ProfilesPage(),
        "startup" => new StartupPage(),
        "proc-profiles" => new ProcessProfilesPage(),
        "overlay-setup" => new OverlaySetupPage(),
        "bios-tune" => new BiosTunePage(),
        "repair" => new RepairPage(),
        "diskmgr" => new DiskManagerPage(),
        "wallpaper" => new WallpaperPage(),
        "monitor-hz" => new MonitorPage(),
        "license" => new LicensePage(),
        "support" or "remote" => new RustDeskSupportPage(),   // Suporte remoto com o RustDesk (rede pública)
        "remote-console" => new RemoteAccessPage(),           // acesso remoto próprio do MB: reserva, fora do menu
        "social" => new SocialPage(),
        "suggest" => new SuggestionsPage(),
        "news" => new NewsPage(),
        "processes" => new ProcessesPage(),
        "largefiles" => new LargeFilesPage(),
        "duplicates" => new DuplicatesPage(),
        "registry" => new RegistryCleanPage(),
        "cleanextras" => new CleanExtrasPage(),
        "shredder" => new ShredderPage(),
        "autoshutdown" => new AutoShutdownPage(),
        "security" => new SecurityPage(),
        "undo" => new UndoCenterPage(),
        "diagnose" => new DiagnosticPage(),
        "postinstall" => new PostInstallPage(),
        "speedtest" => new InternetTestPage(),
        "periphtest" => new PeripheralTestPage(),
        "padcalib" => new PadCalibrationPage(),
        "a11y" => new AccessibilityPage(),
        "recommended" => new RecommendedPage(),
        "cpu-detail" => new ComponentMonitorPage(gpu: false),
        "gpu-detail" => new ComponentMonitorPage(gpu: true),
        "energy" => new EnergyReportPage(),
        "ram-detail" => new MemoryXrayPage(readOnly: !AppServices.License.IsAllowed("memory")),   // antiga aba "Pentes e uso": hoje é a mesma tela
        "disks" => new DisksPage(actions: AppServices.License.IsAllowed("storage")),
        "removable" => new RemovablePage(),
        "latency" => new LatencyPage(),
        "gameboost" => new GameBoostPage(),
        "gamelibrary" => new GameLibraryPage(),
        "gameadvisor" => new GameAdvisorPage(),
        "wifi" => new WifiPage(),
        "visual" => new TweaksPage("Efeitos visuais",
            "Transparência e animações. Em PC fraco, desligar deixa o Windows mais ágil.",
            TweakCategory.Visual),
        "tweaks-perf" => new TweaksPage("Desempenho",
            "Prioridade de CPU, plano de energia e serviços.",
            TweakCategory.Performance),
        "tweaks-game" => new TweaksPage("Ajustes para jogos",
            "Escolha um nível e clique em Aplicar.",
            TweakCategory.Gaming).ForGames(),
        "weekly" => new WeeklyPage(),
        "fans" => new FansPage(),
        "rgb" => new RgbPage(),
        "driver-removal" => new DriverRemovalPage(),
        "tweaks-storage" => new TweaksPage("Ajustes de armazenamento",
            "TRIM do SSD, hibernação, último acesso e nomes curtos do NTFS.",
            TweakCategory.Storage),
        "net-tweaks" => new TweaksPage("Otimizações de rede",
            "Ajustes do Windows que afetam a rede. Meça o ping antes e depois.",
            TweakCategory.Network),
        "privacy" => new TweaksPage("Privacidade",
            "Anúncios, histórico, Copilot, Cortana e SmartScreen.",
            TweakCategory.Privacy),
        "boot" => new TweaksPage("Inicialização e boot",
            "Como o Windows liga e desliga.",
            TweakCategory.Boot),
        "periph" => new TweaksPage("Periféricos",
            "Mouse e teclado.",
            TweakCategory.Peripherals),
        _ => new PlaceholderPage(tile?.Title ?? key, tile?.Description ?? ""),
    };
}
