using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using MBExtreme.Core.Gamepads;

namespace MBExtreme.UI.Pages;

/// <summary>Peças das telas novas do Controle: cartão de escolha com ✓, linha de situação, botão de escolha e título.</summary>
internal static class PadParts
{
    public static readonly Color Yellow = Color.FromRgb(0xFF, 0xC4, 0x00);

    public static TextBlock Title(string text, double size = 15) => new() { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Título da tela à esquerda e os botões à direita.</summary>
    public static DockPanel Header(string title, UIElement? beside, params UIElement[] right)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in right) buttons.Children.Add(b);
        DockPanel.SetDock(buttons, Dock.Right);
        head.Children.Add(buttons);
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(Title(title, 23));
        if (beside is FrameworkElement fe) { fe.Margin = new Thickness(14, 2, 0, 0); fe.VerticalAlignment = VerticalAlignment.Center; left.Children.Add(fe); }
        head.Children.Add(left);
        return head;
    }

    public static Border Card(UIElement child, bool highlight = false)
    {
        var card = PadUi.Card(child);
        card.Padding = new Thickness(18, 16, 18, 16);
        card.Margin = new Thickness(0, 0, 0, 14);
        if (highlight)
        {
            card.Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xC4, 0x00));
            card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xC4, 0x00));
            card.BorderThickness = new Thickness(1);
        }
        return card;
    }

    /// <summary>Cartão clicável: ícone, nome e uma linha; o escolhido fica amarelo com um ✓ no canto.</summary>
    public static Border Pick(string? glyph, string name, string sub, bool on, Action click)
    {
        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (glyph is not null)
            st.Children.Add(new TextBlock
            {
                Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 38, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 8),
                Foreground = on ? new SolidColorBrush(Yellow) : PadUi.Res("MutedBrush"),
            });
        st.Children.Add(new TextBlock { Text = name, FontSize = glyph is null ? 18 : 14.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        if (sub.Length > 0) st.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = PadUi.Res("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var grid = new Grid();
        grid.Children.Add(st);
        if (on)
            grid.Children.Add(new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Yellow), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, -4, 0),
                Child = new TextBlock { Text = "✓", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        var tile = new Border
        {
            Background = on ? new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xC4, 0x00)) : PadUi.Res("Surface2Brush"), BorderBrush = on ? new SolidColorBrush(Yellow) : PadUi.Res("BorderBrush"),
            BorderThickness = new Thickness(on ? 2 : 1), CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 13, 12, 13), Cursor = System.Windows.Input.Cursors.Hand, Child = grid,
        };
        tile.MouseLeftButtonUp += (_, _) => click();
        MBExtreme.UI.Controls.GlassFx.Attach(tile, bar: false);
        return tile;
    }

    /// <summary>Botão de escolha simples (uma opção de um grupo).</summary>
    public static Border Option(string text, bool on, Action click)
    {
        var b = new Border
        {
            Background = on ? new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xC4, 0x00)) : PadUi.Res("Surface2Brush"), BorderBrush = on ? new SolidColorBrush(Yellow) : PadUi.Res("BorderBrush"),
            BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(11), Padding = new Thickness(10, 10, 10, 10), Cursor = System.Windows.Input.Cursors.Hand,
            Child = new TextBlock { Text = text, FontSize = 13.5, FontWeight = on ? FontWeights.Bold : FontWeights.SemiBold, Foreground = on ? new SolidColorBrush(Yellow) : PadUi.Res("TextBrush"), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
        };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.MouseLeftButtonUp += (_, _) => click();
        return b;
    }

    /// <summary>Grade de colunas iguais com o mesmo espaço entre as linhas e as colunas.</summary>
    public static Grid Tiles(int columns, double gap, IReadOnlyList<UIElement> items)
    {
        var g = new Grid();
        for (int c = 0; c < columns; c++)
        {
            if (c > 0) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
        }
        for (int i = 0; i < items.Count; i++)
        {
            if (i % columns == 0)
            {
                if (i > 0) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(gap) });
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            Grid.SetColumn(items[i], i % columns * 2);
            Grid.SetRow(items[i], i / columns * 2);
            g.Children.Add(items[i]);
        }
        return g;
    }

    /// <summary>Linha "● nome / explicação" com um botão opcional à direita.</summary>
    public static Border Status(string brush, string name, string sub, Button? action = null)
    {
        var row = new DockPanel();
        if (action is not null)
        {
            action.Margin = new Thickness(10, 0, 0, 0);
            action.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }
        if (brush.Length > 0)
        {
            var dot = new TextBlock { Text = "●", FontSize = 17, Foreground = PadUi.Res(brush), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            row.Children.Add(dot);
        }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(PadUi.Muted(sub, 12.5));
        row.Children.Add(text);
        return Card(row);
    }

    public static Border Pill(string text, string brush = "TextBrush") => new()
    {
        BorderBrush = PadUi.Res(brush == "TextBrush" ? "BorderBrush" : brush), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(999), Padding = new Thickness(11, 4, 11, 4), Margin = new Thickness(8, 0, 0, 0),
        Child = new TextBlock { Text = text, FontSize = 12.5, Foreground = PadUi.Res(brush) },
    };

    public static Button Small(string text, Action click, bool primary = false)
    {
        var b = PadUi.Button(text, primary);
        b.Margin = new Thickness(0);
        b.Padding = new Thickness(12, 4, 12, 4);
        b.FontSize = 12;
        b.Click += (_, _) => click();
        return b;
    }

    public static bool Copy(string text)
    {
        try { Clipboard.SetText(text); return true; }
        catch (COMException) { return false; }   // outro programa está usando a área de transferência
    }
}

/// <summary>Baixa o instalador oficial mais novo de um driver da emulação, confere e roda (o Windows pede administrador).</summary>
internal static class PadDriverInstall
{
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    public static bool Busy { get; private set; }

    /// <summary>Devolve se instalou e a frase para mostrar.</summary>
    public static async Task<(bool Ok, string Text)> RunAsync(DriverPackage package, string title, Action<string> say)
    {
        if (Busy) return (false, "Espere a outra instalação terminar.");
        Busy = true;
        try
        {
            var (path, asset) = await DriverDownloads.DownloadAsync(Http, package, new Progress<string>(say), CancellationToken.None);
            say(package.Silent ? $"Instalando {asset.Tag}... (o Windows pode pedir permissão)" : "Siga o instalador que abriu (Avançar até o fim).");
            var info = package.Msi ? new ProcessStartInfo("msiexec.exe", $"/i \"{path}\" {package.Arguments}") : new ProcessStartInfo(path, package.Arguments);
            info.UseShellExecute = true;
            info.Verb = "runas";
            info.WorkingDirectory = System.IO.Path.GetDirectoryName(path)!;
            using var process = Process.Start(info) ?? throw new InvalidOperationException("O instalador não abriu.");
            await process.WaitForExitAsync();
            var (ok, reboot) = DriverDownloads.Result(process.ExitCode);
            try { System.IO.File.Delete(path); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
            if (ok && reboot)
                MessageBox.Show($"{title} foi instalado. O Windows precisa reiniciar para o driver começar a funcionar.", "Controle", MessageBoxButton.OK, MessageBoxImage.Information);
            return (ok, ok ? (reboot ? "Instalado. Reinicie o PC para terminar." : "Instalado.") : process.ExitCode is 1602 or 1223 ? "Instalação cancelada." : $"O instalador terminou com erro ({process.ExitCode}).");
        }
        catch (System.ComponentModel.Win32Exception) { return (false, "Instalação cancelada (o Windows não recebeu permissão)."); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException or System.IO.IOException or UnauthorizedAccessException) { return (false, ex.Message); }
        finally { Busy = false; }
    }
}

/// <summary>Mede de quanto em quanto tempo o mouse ou o teclado manda dados, pelos eventos do próprio Windows (Raw Input). Só leitura.</summary>
internal static class RawInputMeter
{
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, uint size);
    [StructLayout(LayoutKind.Sequential)] private struct RawInputDevice { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
    private const int WmInput = 0x00FF;
    private const uint InputSink = 0x100, Remove = 0x1;
    public const ushort Mouse = 2, Keyboard = 6;

    /// <summary>Instantes (ms) dos eventos durante <paramref name="seconds"/>. Null = o Windows não deixou ler.</summary>
    public static async Task<IReadOnlyList<double>?> CaptureAsync(ushort usage, int seconds, Action<int> countdown)
    {
        var times = new List<double>(20000);
        var clock = Stopwatch.StartNew();
        using var sink = new HwndSource(new HwndSourceParameters("MB resposta") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
        sink.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == WmInput && times.Count < 80000) times.Add(clock.Elapsed.TotalMilliseconds);
            return IntPtr.Zero;
        });
        uint size = (uint)Marshal.SizeOf<RawInputDevice>();
        if (!RegisterRawInputDevices(new[] { new RawInputDevice { UsagePage = 1, Usage = usage, Flags = InputSink, Target = sink.Handle } }, 1, size)) return null;
        try
        {
            for (int i = seconds; i > 0; i--) { countdown(i); await Task.Delay(1000); }
        }
        finally
        {
            RegisterRawInputDevices(new[] { new RawInputDevice { UsagePage = 1, Usage = usage, Flags = Remove, Target = IntPtr.Zero } }, 1, size);
            if (AppServices.Kbm.Running) AppServices.Kbm.Start();   // devolve o mouse ao modo controle, se estava ligado
        }
        return times;
    }
}
