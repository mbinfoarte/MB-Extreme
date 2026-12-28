using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.Core.Diagnostics;
using MBExtreme.Core.Memory;
using MBExtreme.Core.Sensors;
using MBExtreme.Core.Settings;

namespace MBExtreme.UI.Widget;

/// <summary>
/// Widget fino: saúde do PC, RAM, CPU, disco e rede numa linha. Três lugares: encaixado na barra de tarefas, fixo num canto (por cima
/// das janelas) ou solto na área de trabalho (as janelas passam por cima). A setinha abre o <see cref="WidgetPanel"/>; o botão direito
/// tem as opções. Some com jogo ou vídeo em tela cheia. O Windows 11 não deixa programas entrarem na barra de tarefas: no modo da
/// barra ele é uma janela posta em cima do espaço livre dela, acompanhando os botões.
/// </summary>
public sealed class FloatingWidget : Window
{
    private const double BarHeight = 28, SidePadding = 8, ArrowWidth = 24, Gap = 6;
    private static readonly Color Yellow = Color.FromRgb(0xFF, 0xC4, 0x00), Muted = Color.FromRgb(0xA8, 0xA8, 0xB0);

    private readonly WindowsUsage _usage = new();
    private readonly MBExtreme.Core.Network.NetworkMonitor _net = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock _health = Value(), _ram = Value(), _cpu = Value(), _disk = Value(), _netText = Value();
    private readonly Dictionary<string, FrameworkElement> _items = new();
    private readonly Border _card = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Height = BarHeight };
    private readonly TextBlock _arrow = new() { Text = "\uE70E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xC9, 0xD1)) };
    private readonly Action _openApp;
    private readonly WidgetNative.WinEventProc _onForeground;   // guardado: o Windows chama enquanto o widget existir
    private IntPtr _hwnd, _hook, _fullscreen;
    private WidgetPanel? _panel;
    private bool _menuOpen, _dragging, _scanning, _light, _closed;
    private int _tick;
    private (double TrayLeft, List<(double Left, double Right)> Buttons)? _bar;

    private static TextBlock Value() => new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Yellow), VerticalAlignment = VerticalAlignment.Center };

    public FloatingWidget(Action openApp)
    {
        _openApp = openApp;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        Title = "MB Extreme";
        Opacity = 0;   // só aparece depois de achar o lugar
        Left = AppServices.Settings.WidgetX;
        Top = AppServices.Settings.WidgetY;
        Content = BuildCard();

        _onForeground = (_, _, _, _, _, _, _) => { if (!_closed) Dispatcher.BeginInvoke(new Action(Place)); };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            WidgetNative.NoFocus(_hwnd);
            _hook = WidgetNative.SetWinEventHook(WidgetNative.EventForeground, WidgetNative.EventForeground, IntPtr.Zero, _onForeground, 0, 0, 0);
        };
        MouseLeftButtonDown += OnDrag;
        MouseRightButtonUp += (_, e) => { e.Handled = true; ShowMenu(); };
        MouseEnter += (_, _) => Look();
        MouseLeave += (_, _) => Look();
        Closed += (_, _) =>
        {
            _closed = true;
            _timer.Stop();
            if (_hook != IntPtr.Zero) WidgetNative.UnhookWinEvent(_hook);
            _panel?.Close();
            _usage.Dispose();
        };
        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { Refresh(); _timer.Start(); };
    }

    // ------------------------------------------------------------ desenho

    private Border BuildCard()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (key, title, width) in WidgetLayout.Items)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Width = width, Height = BarHeight - 2, Background = Brushes.Transparent };
            if (key == WidgetLayout.Health)
            {
                item.Children.Add(new TextBlock { Text = "\uEB52", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = new SolidColorBrush(Muted), Margin = new Thickness(0, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center });
                item.Cursor = Cursors.Hand;
                item.MouseLeftButtonDown += (_, e) => e.Handled = true;
                item.MouseLeftButtonUp += (_, e) => { e.Handled = true; Open("home"); };
                System.Windows.Automation.AutomationProperties.SetName(item, "Saúde do PC");
            }
            else item.Children.Add(new TextBlock { Text = title, FontSize = 11.5, Foreground = new SolidColorBrush(Muted), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            item.Children.Add(key switch { WidgetLayout.Health => _health, WidgetLayout.Ram => _ram, WidgetLayout.Cpu => _cpu, WidgetLayout.Disk => _disk, _ => _netText });
            _items[key] = item;
            row.Children.Add(item);
        }
        var arrow = new Border { Width = ArrowWidth, Height = BarHeight - 4, CornerRadius = new CornerRadius(5), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = _arrow, ToolTip = "Modos do PC e atalhos (botão direito: opções)" };
        System.Windows.Automation.AutomationProperties.SetName(arrow, "Abrir o painel do widget");
        arrow.MouseEnter += (_, _) => arrow.Background = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
        arrow.MouseLeave += (_, _) => arrow.Background = Brushes.Transparent;
        arrow.MouseLeftButtonDown += (_, e) => e.Handled = true;   // não começa a arrastar
        arrow.MouseLeftButtonUp += (_, e) => { e.Handled = true; TogglePanel(); };
        row.Children.Add(arrow);
        _card.Child = row;
        _card.Padding = new Thickness(SidePadding, 0, 2, 0);
        return _card;
    }

    /// <summary>Cores e transparência. Na barra de tarefas não há moldura; se ela for clara, entra um fundo escuro para dar leitura.</summary>
    private void Look()
    {
        bool plain = _inBar && !_light;
        // quase zero, e não transparente: assim o clique ainda é do widget
        _card.Background = new SolidColorBrush(plain ? Color.FromArgb(0x01, 0, 0, 0) : Color.FromArgb(0xF4, 0x10, 0x10, 0x16));
        _card.BorderBrush = new SolidColorBrush(plain ? Colors.Transparent : Color.FromArgb(0x48, 0xFF, 0xC4, 0x00));
        _card.Opacity = IsMouseOver || _menuOpen || _panel is not null ? 1 : Math.Clamp(AppServices.Settings.WidgetOpacity, 0.3, 1);
        _card.Cursor = Mode == WidgetLayout.Free ? Cursors.SizeAll : Cursors.Arrow;
        _arrow.Text = _panel is null ? "\uE70E" : "\uE70D";
    }

    // ------------------------------------------------------------ lugar na tela

    private static string Mode => WidgetLayout.Mode(AppServices.Settings.WidgetMode);

    private bool _inBar;

    private static bool NeverMoved(AppSettings s) => s.WidgetX == -1 && s.WidgetY == -1;

    private void Place()
    {
        if (_closed || _dragging || _hwnd == IntPtr.Zero) return;
        var bar = WidgetNative.FindTaskbar();
        var barRect = WidgetNative.Rect(bar);
        var monitor = WidgetNative.MonitorOf(Mode == WidgetLayout.Free || bar == IntPtr.Zero ? _hwnd : bar);
        if (WidgetNative.Monitor(monitor) is not { } screen) return;
        if (HiddenByFullscreen(monitor)) { SetShown(false); return; }

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double frame = SidePadding + ArrowWidth + 4;   // margens, moldura e setinha
        var chosen = AppServices.Settings.WidgetItems;
        IntPtr? order = _menuOpen || IsMouseOver ? null : WidgetNative.TopMost;   // com o menu ou a dica aberta, não passa por cima deles

        if (Mode == WidgetLayout.Taskbar && barRect is { } b && b.Width > b.Height)
        {
            // barra que se esconde sozinha: o widget se esconde junto
            if (Math.Min(b.Bottom, screen.Full.Bottom) - Math.Max(b.Top, screen.Full.Top) < b.Height / 2) { SetShown(false); return; }
            ScanBar(bar);
            if (_bar is null && _barFailures == 0) return;   // primeira leitura ainda não chegou
        }

        // sem saber onde estão os botões, não arrisca cobrir nenhum: vai para cima do relógio
        if (Mode == WidgetLayout.Taskbar && barRect is { } r && r.Width > r.Height && _bar is { } info)
        {
            double want = (frame + WidgetLayout.WidthOf(chosen) + 2 * Gap) * scale;
            var gap = WidgetLayout.FreeGap(r.Left, info.TrayLeft, info.Buttons, want);
            double free = (gap.Right - gap.Left) / scale - frame - 2 * Gap;
            var fit = WidgetLayout.Fit(chosen, free);
            if (WidgetLayout.WidthOf(fit) <= free)
            {
                _inBar = true;
                var (w, h) = Show(fit, Math.Min(BarHeight, r.Height / scale - 2), scale);
                WidgetNative.Move(_hwnd, gap.Right - Gap * scale - w, r.Top + (r.Height - h) / 2, order);
                SetShown(true);
                return;
            }
        }

        _inBar = false;
        var (width, height) = Show(WidgetLayout.Fit(chosen, double.MaxValue), BarHeight, scale);
        if (Mode == WidgetLayout.Free)
        {
            // por cima só da área de trabalho; com outra janela em uso, vai para trás de todas
            var front = WidgetNative.GetForegroundWindow();
            order = _menuOpen ? null : WidgetNative.IsDesktop(front) ? WidgetNative.TopMost : _panel is null ? WidgetNative.Bottom : null;
            var s = AppServices.Settings;
            (double x, double y) = NeverMoved(s) || WidgetNative.Rect(_hwnd) is not { } now
                ? WidgetLayout.InCorner(screen.Work, WidgetLayout.BottomRight, width, height, 8 * scale)
                : WidgetLayout.Inside(screen.Work, now.Left, now.Top, width, height);
            WidgetNative.Move(_hwnd, x, y, order);
        }
        else
        {
            // canto escolhido; sem espaço na barra (ou barra em pé), fica logo acima do relógio
            string corner = Mode == WidgetLayout.Corner ? AppServices.Settings.WidgetCorner : WidgetLayout.BottomRight;
            var (x, y) = WidgetLayout.InCorner(screen.Work, corner, width, height, 8 * scale);
            WidgetNative.Move(_hwnd, x, y, order);
        }
        SetShown(true);
    }

    /// <summary>Mostra os itens e devolve o tamanho em pixels de verdade.</summary>
    private (double Width, double Height) Show(IReadOnlyList<string> items, double height, double scale)
    {
        foreach (var (key, element) in _items) element.Visibility = items.Contains(key) ? Visibility.Visible : Visibility.Collapsed;
        _card.Height = height;
        _card.Width = SidePadding + WidgetLayout.WidthOf(items) + ArrowWidth + 4;
        Look();
        UpdateLayout();
        return (_card.Width * scale, height * scale);
    }

    private void SetShown(bool shown)
    {
        if (!shown) _panel?.Close();
        var v = shown ? Visibility.Visible : Visibility.Hidden;
        if (Visibility != v) Visibility = v;
        if (shown) Opacity = 1;
    }

    /// <summary>Tela cheia no monitor do widget. Continua valendo se a pessoa só clicou em outro monitor.</summary>
    private bool HiddenByFullscreen(IntPtr monitor)
    {
        var front = WidgetNative.GetForegroundWindow();
        if (front != IntPtr.Zero && WidgetNative.MonitorOf(front) == monitor) _fullscreen = WidgetNative.IsFullscreen(front) ? front : IntPtr.Zero;
        return _fullscreen != IntPtr.Zero && WidgetNative.MonitorOf(_fullscreen) == monitor && WidgetNative.IsFullscreen(_fullscreen);
    }

    private DateTime _scannedAt;
    private int _barFailures;

    private async void ScanBar(IntPtr bar)
    {
        if (_scanning || DateTime.UtcNow - _scannedAt < TimeSpan.FromSeconds(4)) return;
        _scanning = true;
        try
        {
            var read = await Task.Run(() => (Bar: WidgetNative.ReadTaskbar(bar), Light: WidgetNative.LightTaskbar()));
            bool first = _bar is null;
            _barFailures = read.Bar is null ? _barFailures + 1 : 0;
            if (read.Bar is not null || _barFailures >= 3) _bar = read.Bar;   // uma falha passageira não tira o widget do lugar
            _light = read.Light;
            if ((first || _bar is null) && !_closed) _ = Dispatcher.BeginInvoke(new Action(Place));
        }
        finally { _scanning = false; _scannedAt = DateTime.UtcNow; }
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (Mode != WidgetLayout.Free || e.ButtonState != MouseButtonState.Pressed) return;
        _panel?.Close();
        _dragging = true;
        try { DragMove(); }
        finally { _dragging = false; }
        AppServices.Settings.WidgetX = Left;
        AppServices.Settings.WidgetY = Top;
        AppServices.Settings.Save();
    }

    // ------------------------------------------------------------ painel e menu

    /// <summary>Situação do widget, para o registro das fotos automáticas.</summary>
    internal string Describe() => $"na barra={_inBar}, visível={IsVisible}, lugar={WidgetNative.Rect(_hwnd)}, painel={(_panel is null ? "fechado" : WidgetNative.Rect(new WindowInteropHelper(_panel).Handle)?.ToString())}, barra={WidgetNative.Rect(WidgetNative.FindTaskbar())}, botões={_bar?.Buttons.Count}, relógio={_bar?.TrayLeft}, falhas={_barFailures} {WidgetNative.LastError}";

    internal void TogglePanel()
    {
        if (_panel is not null) { _panel.Close(); return; }
        if (WidgetNative.Rect(_hwnd) is not { } me || WidgetNative.Monitor(WidgetNative.MonitorOf(_hwnd)) is not { } screen) return;
        _panel = new WidgetPanel(me, screen.Work, Open);
        _panel.Closed += (_, _) => { _panel = null; if (!_closed) Look(); };
        _panel.Show();
        _panel.Activate();
        Look();
    }

    private void Open(string page) => Open(page, false);

    private void Open(string page, bool auto)
    {
        _panel?.Close();
        _openApp();
        MainWindow.Current?.Go(page, auto);
    }

    private void ShowMenu()
    {
        _panel?.Close();
        var s = AppServices.Settings;
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), Placement = PlacementMode.MousePoint };

        MenuItem Item(ItemsControl parent, string text, Action? click = null, bool on = false)
        {
            var item = new MenuItem { Header = text, Style = (Style)FindResource("DarkMenuItem"), IsChecked = on };
            if (click is not null) item.Click += (_, _) => click();
            parent.Items.Add(item);
            return item;
        }
        void Set(Action change) { change(); s.Save(); Place(); }

        Item(menu, "Abrir o MB Extreme", _openApp);
        var place = Item(menu, "Onde fica");
        Item(place, "Na barra de tarefas", () => Set(() => s.WidgetMode = WidgetLayout.Taskbar), Mode == WidgetLayout.Taskbar);
        foreach (var (key, title) in new[]
        {
            (WidgetLayout.BottomRight, "Fixo no canto inferior direito"), (WidgetLayout.BottomLeft, "Fixo no canto inferior esquerdo"),
            (WidgetLayout.TopRight, "Fixo no canto superior direito"), (WidgetLayout.TopLeft, "Fixo no canto superior esquerdo"),
        })
            Item(place, title, () => Set(() => { s.WidgetMode = WidgetLayout.Corner; s.WidgetCorner = key; }), Mode == WidgetLayout.Corner && s.WidgetCorner == key);
        Item(place, "Solto na área de trabalho (arraste)", () => Set(() =>
        {
            s.WidgetMode = WidgetLayout.Free;
            if (!NeverMoved(s)) { Left = s.WidgetX; Top = s.WidgetY; }   // volta para onde a pessoa tinha deixado
        }), Mode == WidgetLayout.Free);

        var show = Item(menu, "O que mostrar");
        foreach (var (key, title, _) in WidgetLayout.Items)
        {
            MenuItem? item = null;
            item = Item(show, title, () =>
            {
                bool on = s.WidgetItems.Contains(key);
                if (on && s.WidgetItems.Count == 1) return;   // pelo menos um fica
                Set(() => s.WidgetItems = on ? s.WidgetItems.Where(k => k != key).ToList() : s.WidgetItems.Append(key).ToList());
                item!.IsChecked = !on;
            }, s.WidgetItems.Contains(key));
            item.StaysOpenOnClick = true;
        }

        var clear = Item(menu, "Transparência");
        foreach (var (value, title) in new[] { (1.0, "Nenhuma"), (0.8, "Pouca"), (0.55, "Muita") })
            Item(clear, title, () => Set(() => s.WidgetOpacity = value), Math.Abs(s.WidgetOpacity - value) < 0.01);

        menu.Items.Add(new Separator { Margin = new Thickness(6, 4, 6, 4), Background = (Brush)FindResource("BorderBrush") });
        Item(menu, "Esconder o widget", HideWidget).ToolTip = "Para voltar: botão direito no ícone do MB ao lado do relógio";
        menu.Closed += (_, _) => { _menuOpen = false; if (!_closed) Look(); };
        _menuOpen = true;
        Activate();   // sem isto o menu não fecha ao clicar fora
        menu.IsOpen = true;
    }

    private void HideWidget()
    {
        AppServices.Settings.WidgetEnabled = false;
        AppServices.Settings.Save();
        Close();
    }

    // ------------------------------------------------------------ leituras

    private void Refresh()
    {
        try
        {
            var mem = MemoryService.GetStatus();
            _ram.Text = mem.TotalBytes > 0 ? $"{100 - mem.FreePercent:0}%" : "—";
            _cpu.Text = _usage.Cpu() is double c ? $"{c:0}%" : "…";
            _disk.Text = _usage.Disk() is double d ? $"{d:0}%" : "…";
            _netText.Text = Speed(_net.Sample().DownloadBytesPerSecond);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* uma leitura falhou: tenta no próximo segundo */ }
        if (_tick++ % 15 == 0) ShowHealth();
        Place();
    }

    private void ShowHealth()
    {
        var (score, when) = PcHealth.Last();
        _health.Text = score?.ToString() ?? "—";
        _health.Foreground = new SolidColorBrush(score is { } n ? WidgetPanel.HealthColor(n) : Muted);
        _items[WidgetLayout.Health].ToolTip = score is null ? "Saúde do PC: faça uma análise no Painel para ver a nota"
            : $"Saúde do PC: {score} de 100, na análise de {when:dd/MM} às {when:HH:mm}. Clique para abrir o Painel.";
    }

    private static string Speed(double bytesPerSecond) => bytesPerSecond switch
    {
        >= 100 * 1024 * 1024 => $"{bytesPerSecond / (1024 * 1024):0} MB/s",
        >= 1000 * 1024 => $"{bytesPerSecond / (1024 * 1024):0.0} MB/s",
        >= 1024 => $"{bytesPerSecond / 1024:0} KB/s",
        _ => "0 KB/s",
    };
}
