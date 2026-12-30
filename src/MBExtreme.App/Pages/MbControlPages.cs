using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.Core.Gamepads;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Faixa fixa no alto das telas do Controle, no estilo da seleção do menu lateral: o controle ativo e, com ícones,
/// a ligação (USB ou Bluetooth), a bateria e a latência medida.
/// </summary>
/// <summary>Perfil de controle ativo: lista, troca (leva os valores para a emulação) e avisa as telas.</summary>
internal static class PadProfileHub
{
    public static event Action? Changed;

    public static List<PadProfile> All() => PadProfiles.Merge(AppServices.Settings.PadProfiles);

    public static PadProfile? Active => All().FirstOrDefault(p => p.Name == AppServices.Settings.PadActiveProfile);

    public static void Activate(PadProfile p)
    {
        var s = AppServices.Settings;
        s.PadActiveProfile = p.Name;
        PadProfiles.ApplyTo(s.Emulation, p);
        s.Save();
        Changed?.Invoke();
    }

    /// <summary>Chamado quando um jogo abre: entra o perfil ligado ao executável dele (se houver e se o automático estiver ligado).</summary>
    public static void OnGameStarted(string process)
    {
        if (!AppServices.Settings.PadAutoSwitch) return;
        if (PadProfiles.ForGame(All(), process) is { } p && p.Name != AppServices.Settings.PadActiveProfile) Activate(p);
    }

    /// <summary>Caixa "Perfil do jogo" que fica no topo das telas do Controle.</summary>
    public static ComboBox Picker(double width)
    {
        var box = new ComboBox { Width = width, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Perfil do controle (zona morta, curva, gatilhos). Troca sozinho quando o jogo ligado a ele abre." };
        bool filling = false;
        void Fill()
        {
            filling = true;
            box.Items.Clear();
            box.Items.Add(new ComboBoxItem { Content = "Padrão (sem perfil)", Tag = null });
            // organizado: os que a pessoa salvou, depois por jogo (entram sozinhos) e por tipo de jogo
            var all = All();
            var saved = all.Where(p => AppServices.Settings.PadProfiles.Any(x => x.Name == p.Name)).ToList();
            var groups = new[]
            {
                ("MEUS PERFIS", saved),
                ("POR JOGO · entram sozinhos", all.Except(saved).Where(p => p.Games.Count > 0).ToList()),
                ("POR TIPO DE JOGO", all.Except(saved).Where(p => p.Games.Count == 0).ToList()),
            };
            foreach (var (title, list) in groups)
            {
                if (list.Count == 0) continue;
                box.Items.Add(new ComboBoxItem { Content = title, IsEnabled = false, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00)) });
                foreach (var p in list)
                {
                    var item = new ComboBoxItem { Content = p.Name, Tag = p, Padding = new Thickness(14, 3, 6, 3) };
                    box.Items.Add(item);
                    if (p.Name == AppServices.Settings.PadActiveProfile) box.SelectedItem = item;
                }
            }
            if (box.SelectedItem is null) box.SelectedIndex = 0;
            filling = false;
        }
        box.SelectionChanged += (_, _) =>
        {
            if (filling) return;
            if (box.SelectedItem is ComboBoxItem { Tag: PadProfile p }) Activate(p);
            else if (AppServices.Settings.PadActiveProfile.Length > 0) { AppServices.Settings.PadActiveProfile = ""; AppServices.Settings.Save(); Changed?.Invoke(); }
        };
        Action refresh = () => box.Dispatcher.BeginInvoke(new Action(Fill));
        box.Loaded += (_, _) => { Fill(); Changed += refresh; };
        box.Unloaded += (_, _) => Changed -= refresh;
        return box;
    }
}

internal sealed class PadStatusStrip : UserControl
{
    private const string Icons = "Segoe MDL2 Assets";
    private static readonly Brush Yellow = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
    private readonly TextBlock _name = new() { FontSize = 15, FontWeight = FontWeights.Bold };
    private readonly TextBlock _sub = new() { FontSize = 12 };
    private readonly Border _ring = new() { Width = 46, Height = 46, CornerRadius = new CornerRadius(23), BorderThickness = new Thickness(2.5) };
    private readonly TextBlock _ringIcon = new() { Text = "\uE7FC", FontFamily = new FontFamily(Icons), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly (TextBlock Icon, TextBlock Value, TextBlock Caption, Border Box) _conn = Stat(), _battery = Stat(), _latency = Stat();
    private readonly StackPanel _stats = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _off = PadUi.Button("Desligar");

    private static (TextBlock, TextBlock, TextBlock, Border) Stat()
    {
        var icon = new TextBlock { FontFamily = new FontFamily(Icons), FontSize = 18, Foreground = Yellow, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var value = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.Bold };
        var caption = new TextBlock { FontSize = 11, Foreground = PadUi.Res("MutedBrush") };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(value);
        text.Children.Add(caption);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(text);
        var box = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x55, 0x00, 0x00, 0x00)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0), Child = row,
        };
        return (icon, value, caption, box);
    }

    public PadStatusStrip()
    {
        _sub.Foreground = PadUi.Res("MutedBrush");
        _ring.Child = _ringIcon;
        _off.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8E));
        _off.VerticalAlignment = VerticalAlignment.Center;
        _off.ToolTip = "Desliga o controle (só no Bluetooth). Para religar, aperte o botão PS.";
        _off.Click += (_, _) => TurnOff();
        _stats.Children.Add(_conn.Box);
        _stats.Children.Add(_battery.Box);
        _stats.Children.Add(_latency.Box);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(_ring);
        var pick = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        pick.Children.Add(new TextBlock { Text = "Perfil do jogo", FontSize = 11.5, Foreground = PadUi.Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        pick.Children.Add(PadProfileHub.Picker(200));
        grid.Children.Add(pick);
        var text = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(_name);
        text.Children.Add(_sub);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(_stats, 2);
        Grid.SetColumn(pick, 3);
        grid.Children.Add(_stats);
        Grid.SetColumn(_off, 4);
        grid.Children.Add(_off);

        // mesmo estilo da seleção do menu lateral: vidro escuro com brilho amarelo à esquerda
        var glass = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        glass.GradientStops.Add(new GradientStop(Color.FromArgb(0x3A, 0xFF, 0xC4, 0x00), 0));
        glass.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 0xFF, 0xC4, 0x00), 0.35));
        glass.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xC4, 0x00), 1));
        var inner = new Border { Background = glass, CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 10, 14, 10), Child = grid };
        Content = new Border
        {
            Background = PadUi.Res("SurfaceBrush"), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xC4, 0x00)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 16), Child = inner,
        };
    }

    private static string BatteryGlyph(int level) => level >= 95 ? "\uE83F" : ((char)(0xE850 + Math.Clamp(level / 10, 0, 9))).ToString();

    public void Refresh()
    {
        var pads = AppServices.Pads;
        var d = pads.Current;
        if (d is null)
        {
            _ring.BorderBrush = PadUi.Res("MutedBrush");
            _ringIcon.Foreground = PadUi.Res("MutedBrush");
            _name.Text = "Nenhum controle conectado";
            _sub.Text = pads.Status.Length > 0 ? pads.Status : "Ligue pelo cabo USB ou pareie pelo Bluetooth do Windows.";
            _stats.Visibility = Visibility.Collapsed;
            _off.Visibility = Visibility.Collapsed;
            return;
        }
        var s = pads.State;
        _stats.Visibility = Visibility.Visible;
        _ring.BorderBrush = PadUi.Res("OkBrush");
        _ringIcon.Foreground = Yellow;
        _name.Text = pads.DisplayName(d);
        string profile = AppServices.Settings.PadActiveProfile.Length > 0 ? AppServices.Settings.PadActiveProfile : "Padrão";
        _sub.Text = $"Perfil: {profile}" + (pads.Info?.BluetoothAddress is { } mac ? " · " + mac : "") + (AppServices.Emulation.Running ? " · emulação ligada" : "");

        (_conn.Icon.Text, _conn.Value.Text, _conn.Caption.Text) = d.Connection switch
        {
            PadConnection.Bluetooth => ("\uE702", "Bluetooth", "Sem fio · conectado"),
            PadConnection.Usb => ("\uE88E", "Cabo USB", "Com fio · conectado"),
            _ => ("\uE7FC", "XInput", "Controle Xbox"),
        };
        if (s.Battery >= 0)
        {
            _battery.Box.Visibility = Visibility.Visible;
            _battery.Icon.Text = BatteryGlyph(s.Battery);
            _battery.Icon.Foreground = s.Battery <= 20 && !s.Charging ? PadUi.Res("BadBrush") : PadUi.Res("OkBrush");
            _battery.Value.Text = $"{s.Battery}%";
            _battery.Caption.Text = s.Charging ? "Carregando" : s.Cable ? "No cabo" : "Bateria";
        }
        else _battery.Box.Visibility = Visibility.Collapsed;
        double hz = pads.RateHz;
        _latency.Icon.Text = "\uEC4A";
        _latency.Value.Text = hz > 0 ? $"{1000 / hz:0.0} ms" : "—";
        _latency.Caption.Text = hz > 0 ? $"Latência · {hz:0} Hz" : "Latência · mexa o controle";
        _off.Visibility = d.Connection == PadConnection.Bluetooth ? Visibility.Visible : Visibility.Collapsed;
    }

    internal static void TurnOff()
    {
        string? mac = AppServices.Pads.Info?.BluetoothAddress;
        if (mac is null || !MBExtreme.Core.Gamepads.WinBluetooth.Disconnect(mac))
            MessageBox.Show("Não foi possível desligar pelo PC. Segure o botão PS por 10 segundos para desligar o controle.", "Controle", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}

/// <summary>Base das telas do Controle: faixa de status, título e a leitura do controle enquanto a tela está aberta.</summary>
internal abstract class MbControlPageBase : UserControl
{
    protected readonly PadStatusStrip Strip = new();
    protected readonly StackPanel Body = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private int _tick;

    /// <param name="more">Explicação longa, escondida atrás de "Saiba mais".</param>
    protected MbControlPageBase(string title, string subtitle, string more = "")
    {
        var root = new StackPanel { Margin = new Thickness(28, 18, 28, 28) };
        root.Children.Add(Strip);
        root.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.SemiBold });
        var description = new TextBlock { Text = subtitle, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = PadUi.Res("MutedBrush"), Margin = new Thickness(0, 4, 0, 14) };
        root.Children.Add(description);
        if (more.Length > 0) root.Children.Add(SaibaMais.Attach(description, more, new Thickness(0, -8, 0, 14)));
        root.Children.Add(Body);
        Start(root);
    }

    /// <summary>Tela sem a faixa do controle e sem o título (o nome já está na aba escolhida).</summary>
    protected MbControlPageBase()
    {
        var root = new StackPanel { Margin = new Thickness(28, 14, 28, 24) };
        root.Children.Add(Body);
        Start(root);
    }

    private void Start(StackPanel root)
    {
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        _timer.Tick += (_, _) =>
        {
            Live(AppServices.Pads.State);
            if (_tick % 15 == 0) Strip.Refresh();
            if (_tick++ % 30 == 0) Slow();
        };
        Loaded += (_, _) => { AppServices.Pads.Attach(); _timer.Start(); Strip.Refresh(); Slow(); };
        Unloaded += (_, _) => { _timer.Stop(); AppServices.Pads.Detach(); };
    }

    /// <summary>Chamado ~30 vezes por segundo com o estado atual.</summary>
    protected virtual void Live(PadState s) { }

    /// <summary>Chamado 2 vezes por segundo (informações que mudam devagar).</summary>
    protected virtual void Slow() { }
}

/// <summary>Telas do Controle que ainda vão chegar: mostram o que vem e em que etapa.</summary>
internal sealed class MbSoonPage : MbControlPageBase
{
    public MbSoonPage(string title, string subtitle, params string[] items) : base(title, subtitle)
    {
        var list = new StackPanel();
        list.Children.Add(new TextBlock { Text = "Em construção", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = PadUi.Res("WarnBrush"), Margin = new Thickness(0, 0, 0, 8) });
        foreach (string item in items) list.Children.Add(new TextBlock { Text = "•  " + item, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        Body.Children.Add(PadUi.Card(list));
    }
}
