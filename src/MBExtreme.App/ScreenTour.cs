using MBExtreme.Core.Settings;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MBExtreme.UI.Pages;

namespace MBExtreme.UI;

/// <summary>
/// Modo de fotos das telas, só para o GitHub Actions (CI): abre cada tela do programa numa janela, tira uma foto de cada parte
/// (rolando as telas compridas) e salva em PNG, para revisar os layouts sem um Windows na mão. Não deixa mexer em nada:
/// a janela fecha sozinha no fim. Fora do CI o argumento é ignorado.
/// </summary>
internal static class ScreenTour
{
    public const string Argument = "--fotos-das-telas";
    private const int Width = 1180, Height = 860, MaxShotsPerPage = 4;

    /// <summary>Só vale dentro do GitHub Actions.</summary>
    public static bool Requested(string[] args) =>
        args.Length >= 2 && args[0] == Argument && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    /// <summary>Todas as telas finais: as do menu, as abas dos módulos (e abas de abas) e as do Painel de ferramentas.</summary>
    public static IReadOnlyList<string> Keys()
    {
        var keys = new List<string>();
        void Add(string key)
        {
            if (NavigationMap.IsAdmin(key) || key == "service" || keys.Contains(key)) return;   // telas do administrador e o atendimento (dados de clientes) ficam de fora
            if (NavigationMap.Hubs.TryGetValue(key, out var tabs)) { foreach (var t in tabs) Add(t.Key); return; }
            keys.Add(key);
        }
        foreach (var item in NavigationMap.Sidebar.SelectMany(s => s.Items)) Add(item.Key);
        foreach (var (key, _) in NavigationMap.PadSections) Add(key);
        Add("pad-overclock");
        foreach (var tile in NavigationMap.Modules.SelectMany(m => m.Tiles)) Add(tile.Key);
        keys.Add(GamesTab);   // aba Jogos da Central de Rede (com o Ping por jogo medido)
        return keys;
    }

    /// <summary>Foto extra: a aba Jogos da Central de Rede, antes e depois de medir o Ping por jogo.</summary>
    private const string GamesTab = "netcenter-jogos";

    public static async Task RunAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        var host = new ContentControl();
        var window = new Window
        {
            Title = "MB Extreme · fotos das telas", Width = Width, Height = Height, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = (Brush)Application.Current.FindResource("BgBrush"), Foreground = (Brush)Application.Current.FindResource("TextBrush"),
            Content = new Border { Padding = new Thickness(24, 16, 24, 16), Child = host },
        };
        window.Show();
        string logFile = Path.Combine(folder, "lista.txt");
        void Log(string line) { try { File.AppendAllText(logFile, line + Environment.NewLine); } catch (IOException) { } }
        Log("Começou: " + Keys().Count + " telas");
        int n = 0;
        foreach (string key in Keys())
        {
            n++;
            string name = $"{n:000}-{Safe(key)}";
            Log(name + ": abrindo");
            try
            {
                host.Content = key switch
                {
                    "home" => new DashboardPage(),
                    "live" => new DashboardPage(live: true),
                    GamesTab => new InternetTestPage("games"),
                    _ => MainWindow.CreateInner(key, NavigationMap.TileOf(key)),
                };
                await Task.Delay(2500);   // a tela carrega listas e sensores
                if (key == "home")
                {
                    // o Painel analisa sozinho: uma foto no meio da análise (raio e item aceso) e as outras no fim
                    Save(window, Path.Combine(folder, name + "-analisando.png"));
                    await Task.Delay(30000);
                }
                if (key == GamesTab && host.Content is InternetTestPage games)
                {
                    // mede o primeiro jogo da lista (até 60 s) para a foto mostrar o resultado
                    await Task.WhenAny(games.MeasureGamePingForTourAsync(), Task.Delay(60000));
                    await Task.Delay(800);
                }
                int shots = 0;
                var scroll = FindScroll(host);
                while (true)
                {
                    Save(window, Path.Combine(folder, shots == 0 ? name + ".png" : $"{name}-{shots + 1}.png"));
                    shots++;
                    if (scroll is null || shots >= MaxShotsPerPage || scroll.VerticalOffset + scroll.ViewportHeight >= scroll.ExtentHeight - 1) break;
                    scroll.ScrollToVerticalOffset(scroll.VerticalOffset + scroll.ViewportHeight - 60);
                    await Task.Delay(400);
                }
                if (key is "tweaks-game" or "tweaks-all" && host.Content is TweaksPage page)
                {
                    // os ajustes com um nível escolhido: cartões marcados e o Aplicar aceso
                    scroll?.ScrollToTop();
                    page.ShowLevel(MBExtreme.Core.Tweaks.TweakLevel.Advanced);
                    await Task.Delay(600);
                    Save(window, Path.Combine(folder, name + "-avancado.png"));
                }
                Log($"{name}: {shots} foto(s)");
            }
            catch (Exception ex)
            {
                Log($"{name}: erro ao abrir ({ex.GetType().Name}: {ex.Message})");
            }
            finally
            {
                host.Content = null;
            }
        }
        try { await PromoShotsAsync(window, folder); }
        catch (Exception ex) { Log($"promoções: erro ({ex.GetType().Name}: {ex.Message})"); }
        try { await WidgetShotsAsync(folder, Log); }
        catch (Exception ex) { Log($"widget: erro ({ex.GetType().Name}: {ex.Message})"); }
        // telas do administrador com dados de exemplo (nenhuma conversa com o servidor)
        foreach (var item in NavigationMap.Areas[^1].Items.Where(i => NavigationMap.IsAdmin(i.Key)))
        {
            try
            {
                host.Content = MainWindow.CreateInner(item.Key, NavigationMap.TileOf(item.Key));
                await Task.Delay(1800);
                Save(window, Path.Combine(folder, $"650-{Safe(item.Key)}.png"));
            }
            catch (Exception ex) { Log($"{item.Key}: erro ({ex.GetType().Name}: {ex.Message})"); }
        }
        host.Content = null;
        try { await MenuShotsAsync(folder); }
        catch (Exception ex) { Log($"menu: erro ({ex.GetType().Name}: {ex.Message})"); }
        Log("Terminou");
        window.Close();
    }

    /// <summary>O programa inteiro com o menu aberto em cada área, no tamanho normal da janela.</summary>
    private static async Task MenuShotsAsync(string folder)
    {
        AppServices.Settings.WidgetEnabled = false;
        AppServices.Settings.RemoteAutoListen = false;
        var main = new MainWindow();
        main.Show();
        await Task.Delay(4000);
        foreach (var area in NavigationMap.Areas)
        {
            main.Go(area.Items[0].Key);
            await Task.Delay(2500);
            Save(main, Path.Combine(folder, $"700-menu-{Safe(area.Short)}.png"));
        }
        main.Hide();
    }

    /// <summary>A faixa e o cartão do menu na promoção de verão.</summary>
    private static async Task PromoShotsAsync(Window window, string folder)
    {
        var old = window.Content;
        var content = new ContentControl { Content = new DashboardPage() };
        var side = new StackPanel { Margin = new Thickness(10), VerticalAlignment = VerticalAlignment.Bottom };
        var profile = new Border { Height = 48 };
        side.Children.Add(profile);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        NameScope.SetNameScope(grid, new NameScope());
        grid.RegisterName("ProfileCard", profile);
        Grid.SetColumn(content, 1);
        grid.Children.Add(side);
        grid.Children.Add(content);
        window.Content = grid;
        BlackFridayStrip.PreviewAt = new DateTimeOffset(2027, 1, 15, 12, 0, 0, TimeSpan.FromHours(-3));
        try
        {
            _ = new BlackFridayStrip(grid, content);
            await Task.Delay(4000);
            Save(window, Path.Combine(folder, "800-promocao-verao.png"));
        }
        finally
        {
            BlackFridayStrip.PreviewAt = null;
            window.Content = old;
        }
    }

    /// <summary>O widget em cada lugar, fechado e com o painel, em fotos da tela inteira (mostram se ele encaixou na barra de tarefas).</summary>
    private static async Task WidgetShotsAsync(string folder, Action<string> log)
    {
        var s = AppServices.Settings;
        var widget = new Widget.FloatingWidget(() => { });
        widget.Show();
        foreach (string mode in new[] { WidgetLayout.Taskbar, WidgetLayout.Corner, WidgetLayout.Free })
        {
            s.WidgetMode = mode;
            await Task.Delay(6000);   // lê a barra de tarefas e se encaixa
            Screen(Path.Combine(folder, $"900-widget-{mode}.png"));
            widget.TogglePanel();
            await Task.Delay(1500);
            Screen(Path.Combine(folder, $"900-widget-{mode}-painel.png"));
            log($"widget {mode}: {widget.Describe()}");
            widget.TogglePanel();
        }
        widget.Close();
    }

    private static void Screen(string path)
    {
        using var bitmap = new System.Drawing.Bitmap((int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight);
        using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(0, 0, 0, 0, bitmap.Size);
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static string Safe(string key) => string.Concat(key.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));

    /// <summary>A rolagem principal da tela: o maior ScrollViewer que rola na vertical.</summary>
    private static ScrollViewer? FindScroll(DependencyObject root)
    {
        ScrollViewer? best = null;
        double bestArea = 0;
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is ScrollViewer sv && sv.ExtentHeight > sv.ViewportHeight + 1 && sv.ActualWidth * sv.ActualHeight > bestArea)
            {
                best = sv;
                bestArea = sv.ActualWidth * sv.ActualHeight;
            }
            int count = VisualTreeHelper.GetChildrenCount(current);
            for (int i = 0; i < count; i++) stack.Push(VisualTreeHelper.GetChild(current, i));
        }
        return best;
    }

    private static void Save(Window window, string path)
    {
        window.UpdateLayout();
        if (window.Content is not FrameworkElement content || content.ActualWidth < 1) return;
        var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        // fundo primeiro e a tela por cima no tamanho real (um VisualBrush esticava as telas estreitas até a largura toda)
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
            dc.DrawRectangle(window.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
        bitmap.Render(background);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
