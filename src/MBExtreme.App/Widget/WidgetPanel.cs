using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MBExtreme.Core.Diagnostics;
using MBExtreme.Core.Settings;

namespace MBExtreme.UI.Widget;

/// <summary>
/// Painel do widget: saúde do PC, modos e atalhos. Abre para o lado que tem espaço e nunca cobre a barra de tarefas. Fecha ao clicar fora.
/// </summary>
internal sealed class WidgetPanel : Window
{
    private readonly TextBlock _status = new() { FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xB0)), TextWrapping = TextWrapping.Wrap };
    private readonly UniformGrid _modes = new() { Columns = 4 };
    private readonly Action<string, bool> _open;
    private bool _closing;

    internal static Color HealthColor(int score) => HealthScore.Level(score) switch
    {
        2 => Color.FromRgb(0x3D, 0xDC, 0x97), 1 => Color.FromRgb(0xFF, 0xC4, 0x00), _ => Color.FromRgb(0xFF, 0x8A, 0x8A),
    };

    public WidgetPanel(ScreenRect widget, ScreenRect work, Action<string, bool> open)
    {
        _open = open;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        UseLayoutRounding = true;
        Width = 316;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        // nasce já no monitor do widget, para medir na escala certa
        var dpi = VisualTreeHelper.GetDpi(this);
        Left = widget.Left / dpi.DpiScaleX;
        Top = work.Top / dpi.DpiScaleY;
        Title = "Painel do widget";
        Content = Build();
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => { if (!_closing) Close(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Loaded += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var (x, y) = WidgetLayout.Panel(widget, work, ActualWidth * scale, ActualHeight * scale, 8 * scale);
            WidgetNative.Move(hwnd, x, y, null);
        };
    }

    private UIElement Build()
    {
        var stack = new StackPanel();

        var (score, when) = PcHealth.Last();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Abrir o Painel" };
        head.MouseLeftButtonUp += (_, e) => { e.Handled = true; _open("home", false); };
        var number = new TextBlock
        {
            Text = score?.ToString() ?? "—", FontSize = 26, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0),
            Foreground = new SolidColorBrush(score is { } n ? HealthColor(n) : Color.FromRgb(0xA8, 0xA8, 0xB0)),
        };
        DockPanel.SetDock(number, Dock.Left);
        head.Children.Add(number);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = score is { } p ? HealthScore.Headline(p) : "Saúde ainda não medida", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        texts.Children.Add(new TextBlock
        {
            Text = when is { } w ? (w.Date == DateTime.Today ? $"Análise de hoje às {w:HH:mm}" : $"Análise de {w:dd/MM} às {w:HH:mm}") : "Clique aqui e faça uma análise",
            FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xB0)),
        });
        head.Children.Add(texts);
        stack.Children.Add(head);

        BuildModes();
        stack.Children.Add(_modes);
        _status.Text = PcModes.Status();
        _status.Margin = new Thickness(2, 5, 2, 9);
        stack.Children.Add(_status);

        var acts = new UniformGrid { Columns = 3 };
        acts.Children.Add(Tile("\uE7C8", "Gravar", null, false, () => { _open("record", false); return Task.CompletedTask; }));
        // salvar o lance sem sair do jogo (precisa do replay ligado no estúdio)
        acts.Children.Add(Tile("\uE7C8", "Lance", "Salva os últimos segundos (com o Replay ligado no Estúdio)", false, async () =>
        {
            if (!AppServices.Studio.IsRunning) { _open("record", false); return; }
            await AppServices.Studio.SaveReplayAsync();
        }));
        foreach (var (glyph, text, key, auto) in new[]
        {
            ("\uE74D", "Limpar", "cleanup", true), ("\uE945", "Otimizar", "tweaks-all", false),
            ("\uE72E", "Proteção", "security", false), ("\uE8F2", "Suporte", "support", false),
        })
            acts.Children.Add(Tile(glyph, text, null, false, () => { _open(key, auto); return Task.CompletedTask; }));
        stack.Children.Add(acts);

        return new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 11, 7, 7), Child = stack,
            Background = new SolidColorBrush(Color.FromArgb(0xF8, 0x11, 0x11, 0x16)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x5A, 0xFF, 0xC4, 0x00)), BorderThickness = new Thickness(1),
        };
    }

    private void BuildModes()
    {
        _modes.Children.Clear();
        foreach (var mode in new[] { PcModes.Mode.Normal, PcModes.Mode.Gamer, PcModes.Mode.Turbo, PcModes.Mode.Silencioso })
        {
            var (title, sub) = PcModes.Describe(mode);
            _modes.Children.Add(Tile(null, title, sub, PcModes.Current == mode, async () =>
            {
                _modes.IsEnabled = false;
                _status.Text = "Aplicando...";
                try { await PcModes.ApplyAsync(mode); }
                finally { _modes.IsEnabled = true; _status.Text = PcModes.Status(); BuildModes(); }
            }));
        }
    }

    private static Button Tile(string? glyph, string text, string? tip, bool on, Func<Task> click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (glyph is not null) row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00)) });
        row.Children.Add(new TextBlock { Text = text, FontSize = 11.5, Foreground = Brushes.White });
        var normal = new SolidColorBrush(on ? Color.FromArgb(0x33, 0xFF, 0xC4, 0x00) : Color.FromRgb(0x1B, 0x1B, 0x1F));
        var border = new Border
        {
            CornerRadius = new CornerRadius(7), Padding = new Thickness(2, 7, 2, 7), BorderThickness = new Thickness(1), Child = row, Background = normal,
            BorderBrush = new SolidColorBrush(on ? Color.FromRgb(0xFF, 0xC4, 0x00) : Color.FromRgb(0x2A, 0x2A, 0x30)),
        };
        border.MouseEnter += (_, _) => border.Background = new SolidColorBrush(on ? Color.FromArgb(0x48, 0xFF, 0xC4, 0x00) : Color.FromRgb(0x29, 0x29, 0x30));
        border.MouseLeave += (_, _) => border.Background = normal;
        var button = new Button
        {
            Content = border, Margin = new Thickness(0, 0, 5, 5), Padding = new Thickness(0), Cursor = Cursors.Hand, ToolTip = tip,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) },
        };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.Click += async (_, _) => await click();
        return button;
    }
}
