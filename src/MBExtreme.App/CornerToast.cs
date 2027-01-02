using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.UI.Widget;

namespace MBExtreme.UI;

/// <summary>
/// Aviso do MB Extreme no canto da tela, perto do relógio: título, texto e até dois botões. Aparece mesmo com o programa na bandeja,
/// não tira o foco do que a pessoa está fazendo e espera o jogo em tela cheia terminar. Um por vez; os outros esperam na fila.
/// </summary>
internal sealed class CornerToast : Window
{
    /// <param name="Seconds">Quanto tempo fica na tela (parado enquanto o mouse está em cima).</param>
    /// <param name="Urgent">Pedido de ajuda: toca um som e passa na frente da fila.</param>
    public sealed record Note(string Title, string Text, string Button = "", Action? Click = null, string Later = "Agora não", Action? Shown = null, int Seconds = 20, bool Urgent = false);

    private static readonly List<Note> Waiting = new();
    private static CornerToast? s_open;
    private static DispatcherTimer? s_retry;

    /// <summary>Coloca na fila. Chamar na linha da interface.</summary>
    public static void Show(Note toast)
    {
        if (toast.Urgent) Waiting.Insert(0, toast); else Waiting.Add(toast);
        Next();
    }

    private static void Next()
    {
        if (s_open is not null || Waiting.Count == 0) return;
        if (!Waiting[0].Urgent && Busy())
        {
            // jogo ou apresentação em tela cheia: tenta de novo daqui a pouco
            if (s_retry is null)
            {
                s_retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
                s_retry.Tick += (_, _) => { s_retry!.Stop(); Next(); };
            }
            s_retry.Start();
            return;
        }
        var toast = Waiting[0];
        Waiting.RemoveAt(0);
        s_open = new CornerToast(toast);
        ((Window)s_open).Show();
        if (toast.Urgent) System.Media.SystemSounds.Exclamation.Play();
        toast.Shown?.Invoke();
    }

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    /// <summary>Tela cheia (2), jogo em tela cheia (3) ou apresentação (4): o Windows pede para não incomodar.</summary>
    private static bool Busy() => SHQueryUserNotificationState(out int state) == 0 && state is 2 or 3 or 4;

    private CornerToast(Note c)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        FontFamily = new FontFamily("Segoe UI");
        Title = c.Title;

        Brush Res(string key) => (Brush)Application.Current.FindResource(key);
        var yellow = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        text.Children.Add(new TextBlock { Text = c.Title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Res("TextBrush"), Margin = new Thickness(0, 0, 22, 0) });
        if (c.Text.Length > 0) text.Children.Add(new TextBlock { Text = c.Text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush"), Margin = new Thickness(0, 2, 0, 0) });
        if (c.Button.Length > 0)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            Button B(string label, string style, Action? click)
            {
                var b = new Button { Content = label, Style = (Style)Application.Current.FindResource(style), Padding = new Thickness(14, 5, 14, 6), FontSize = 12.5, Margin = new Thickness(0, 0, 8, 0) };
                b.Click += (_, _) => { Close(); click?.Invoke(); };
                return b;
            }
            row.Children.Add(B(c.Button, "PrimaryButton", c.Click));
            row.Children.Add(B(c.Later, "GhostButton", null));
            text.Children.Add(row);
        }

        var close = new TextBlock { Text = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = Res("MutedBrush") };
        var closeBox = new Border { Background = Brushes.Transparent, Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -6, 0), Cursor = System.Windows.Input.Cursors.Hand, Child = close, ToolTip = "Fechar" };
        closeBox.MouseLeftButtonUp += (_, _) => Close();
        var logo = new Border
        {
            Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Background = yellow, VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = "MB", FontSize = 14, FontWeight = FontWeights.Black, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var body = new DockPanel();
        DockPanel.SetDock(logo, Dock.Left);
        body.Children.Add(logo);
        body.Children.Add(text);
        var grid = new Grid();
        grid.Children.Add(body);
        grid.Children.Add(closeBox);
        Content = new Border { CornerRadius = new CornerRadius(14), Background = Res("Surface2Brush"), BorderBrush = yellow, BorderThickness = new Thickness(1.5), Padding = new Thickness(14), Child = grid };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(c.Seconds) };
        timer.Tick += (_, _) => { timer.Stop(); Close(); };
        MouseEnter += (_, _) => timer.Stop();
        MouseLeave += (_, _) => timer.Start();
        SourceInitialized += (_, _) => WidgetNative.NoFocus(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => { Place(); timer.Start(); };
        SizeChanged += (_, _) => Place();
        Closed += (_, _) => { timer.Stop(); s_open = null; Dispatcher.BeginInvoke(new Action(Next)); };
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 14;
        Top = area.Bottom - ActualHeight - 14;
    }
}
