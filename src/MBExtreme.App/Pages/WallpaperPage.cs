using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MBExtreme.Core.Wallpaper;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Papel de parede: artes 4K do MB Extreme, galeria online com licença de uso (Pexels) e imagens do seu PC, em grade como a
/// biblioteca de jogos. Um clique no cartão já aplica, na resolução de cada monitor.
/// </summary>
public sealed class WallpaperPage : ToolPageBase
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "wallpapers");

    private IReadOnlyList<WallpaperMonitor> _monitors = Array.Empty<WallpaperMonitor>();
    private string? _targetMonitorId;   // nulo = todos os monitores
    private WallpaperFit _fit = WallpaperFit.Fill;
    private string _tab = "mb";
    private bool _applying;
    private string _applied = "";       // cartão aplicado agora (ganha o "Em uso")
    private readonly StackPanel _top = new();
    private readonly StackPanel _intro = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly AdaptiveGrid _grid = new() { MinItemWidth = 270, MaxItemWidth = 420, Gap = 14 };
    private readonly TextBox _search = new() { Width = 260, Padding = new Thickness(8, 5, 8, 5) };
    private readonly Dictionary<string, Action<string>> _labels = new();   // muda o texto do botão de cada cartão

    public WallpaperPage() : base("Papel de parede", "Clique numa imagem e ela já vai para a sua área de trabalho, no tamanho certo de cada monitor.")
    {
        _fit = (WallpaperFit)Math.Clamp(AppServices.Settings.WallpaperFit, 0, 5);
        Body.Children.Add(_top);
        Body.Children.Add(_intro);
        Body.Children.Add(_grid);
        _search.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) await SearchOnlineAsync(); };
        Loaded += (_, _) => { _monitors = SafeMonitors(); BuildTop(); ShowTab(_tab); };
    }

    private static IReadOnlyList<WallpaperMonitor> SafeMonitors()
    {
        try { return DesktopWallpaper.Monitors(); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { return Array.Empty<WallpaperMonitor>(); }
    }

    /// <summary>Uma linha só: de onde vem a imagem, em qual monitor e o "Voltar o de antes".</summary>
    private void BuildTop()
    {
        _top.Children.Clear();
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var (key, label) in new[] { ("mb", "MB Extreme 4K"), ("pc", "Do meu PC"), ("online", "Galeria online") })
        {
            string k = key;
            AddChip(row, label, key == _tab, () => { ShowTab(k); BuildTop(); });
        }
        if (_monitors.Count > 1)
        {
            row.Children.Add(new Border { Width = 1, Background = Brush("BorderBrush"), Margin = new Thickness(8, 2, 14, 8) });
            AddChip(row, "Todos os monitores", _targetMonitorId is null, () => { _targetMonitorId = null; BuildTop(); });
            foreach (var m in _monitors)
            {
                var mon = m;
                AddChip(row, $"{m.Name} · {m.Resolution}" + (m.Primary ? " (principal)" : ""), _targetMonitorId == m.Id, () => { _targetMonitorId = mon.Id; BuildTop(); });
            }
        }
        if (AppServices.Settings.WallpaperBefore.Count > 0)
        {
            var back = new Button { Content = "Voltar o de antes", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(12, 4, 12, 4), FontSize = 12, Margin = new Thickness(8, 0, 0, 6), ToolTip = "Põe de volta o papel de parede que você tinha antes do MB" };
            back.Click += async (_, _) => await RestoreAsync();
            row.Children.Add(back);
        }
        _top.Children.Add(row);
    }

    private static void AddChip(Panel host, string text, bool on, Action click)
    {
        var chip = new ToggleButton { Style = (Style)Application.Current.FindResource("ChipToggle"), Content = text, IsChecked = on, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 4, 12, 4), FontSize = 12 };
        chip.Click += (_, _) => click();
        host.Children.Add(chip);
    }

    private void ShowTab(string key)
    {
        _tab = key;
        _intro.Children.Clear();
        ClearCards();
        switch (key)
        {
            case "online": ShowOnline(); break;
            case "pc": ShowPc(); break;
            default: _ = LoadGalleryAsync(); break;
        }
    }

    private void ClearCards() { _grid.Children.Clear(); _labels.Clear(); }

    private void Intro(UIElement e) { _intro.Children.Clear(); _intro.Children.Add(e); }

    // ---------------------------------------------------------------- MB Extreme
    private async Task LoadGalleryAsync()
    {
        Intro(Muted("Carregando a galeria...", 12));
        var items = MbGallery.Sharp(await MbGallery.LoadAsync(Http, Folder));
        if (_tab != "mb") return;   // trocou de aba enquanto carregava
        _intro.Children.Clear();
        ClearCards();
        if (items.Count == 0)
        {
            Intro(Muted("Sem internet agora: a galeria não carregou. Enquanto isso, use uma imagem do seu PC.", 12));
            return;
        }
        foreach (var item in items)
        {
            var it = item;
            if (Picture(MbGallery.UrlOf(item.Thumb), 560) is not { } thumb) continue;
            string formats = string.Join(" · ", it.AllVariants().Select(v => v.Kind switch { "ultrawide" => "21:9", "vertical" => "em pé", _ => "4K" }).Distinct());
            AddCard("mb:" + it.Id, thumb, it.Title, formats, async (w, h) => await MbGallery.DownloadAsync(Http, MbGallery.Pick(it, w, h), Folder));
        }
    }

    private static BitmapImage? Picture(string address, int width)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri(address);
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = width;
            img.EndInit();
            return img;
        }
        catch (Exception ex) when (ex is UriFormatException or NotSupportedException or IOException or FileFormatException) { return null; }
    }

    // ---------------------------------------------------------------- Galeria online (Pexels)
    private void ShowOnline()
    {
        if (!Pexels.HasKey(AppServices.Settings.PexelsApiKey))
        {
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = "A galeria online usa o Pexels, um banco de fotos grátis com licença de uso. Cole a sua chave do Pexels (também é grátis):", FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextBrush") });
            var keyBox = new TextBox { Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 6, 0, 6), Width = 420, HorizontalAlignment = HorizontalAlignment.Left };
            box.Children.Add(keyBox);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-12, 0, 0, 0) };
            row.Children.Add(SmallButton("Salvar chave", (_, _) =>
            {
                if (!Pexels.HasKey(keyBox.Text)) { SetStatus("Cole uma chave válida do Pexels.", "WarnBrush"); return; }
                AppServices.Settings.PexelsApiKey = keyBox.Text.Trim();
                AppServices.Settings.Save();
                ShowTab("online");
            }, true));
            row.Children.Add(SmallButton("Pegar chave grátis", (_, _) => Open(Pexels.GetKeyUrl)));
            box.Children.Add(row);
            Intro(CardOf(box));
            return;
        }
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        System.Windows.Automation.AutomationProperties.SetName(_search, "Procurar papel de parede");
        bar.Children.Add(UiTree.Free(_search));
        bar.Children.Add(SmallButton("Procurar", async (_, _) => await SearchOnlineAsync(), true));
        Intro(bar);
        _ = SearchOnlineAsync();   // sem palavra: as fotos escolhidas do dia
    }

    private async Task SearchOnlineAsync()
    {
        SetStatus("Procurando imagens 4K...");
        IReadOnlyList<OnlinePhoto> photos;
        try { photos = await Pexels.SearchAsync(Http, AppServices.Settings.PexelsApiKey, _search.Text, 1, CancellationToken.None); }
        catch (Exception ex) { SetStatus("Não foi possível buscar: " + ex.Message, "BadBrush"); return; }
        if (_tab != "online") return;
        ClearCards();
        if (photos.Count == 0) { SetStatus("Nada encontrado em 4K (ou a chave é inválida). Tente outra palavra.", "WarnBrush"); return; }
        SetStatus($"{photos.Count} imagens 4K.", "OkBrush");
        foreach (var photo in photos)
        {
            var p = photo;
            if (Picture(photo.ThumbUrl, 560) is not { } img) continue;
            AddCard("px:" + p.Id, img, "Foto de " + photo.Author, $"{p.Width} × {p.Height} · Pexels", async (_, _) => await Pexels.DownloadAsync(Http, p, Folder, CancellationToken.None));
        }
    }

    // ---------------------------------------------------------------- Do meu PC
    private void ShowPc()
    {
        var box = new StackPanel();
        box.Children.Add(new TextBlock { Text = "Escolha uma imagem sua. Ela é aplicada na hora.", FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextBrush") });
        var fits = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
        foreach (WallpaperFit fit in Enum.GetValues(typeof(WallpaperFit)))
        {
            var f = fit;
            if (fit == WallpaperFit.Span && _monitors.Count < 2) continue;   // "esticar nos monitores" só com 2+
            AddChip(fits, WallpaperFitText.Label(fit), _fit == fit, () => { _fit = f; AppServices.Settings.WallpaperFit = (int)f; AppServices.Settings.Save(); ShowTab("pc"); });
        }
        box.Children.Add(fits);
        var pick = SmallButton("Escolher imagem...", async (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Imagens (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp", Title = "Escolha a imagem do papel de parede" };
            if (dialog.ShowDialog() != true) return;
            string file = dialog.FileName;
            if (Picture(file, 560) is not { } img) { SetStatus("Não consegui abrir essa imagem.", "BadBrush"); return; }
            ClearCards();
            string key = "pc:" + file;
            Task<string?> Resolve(int w, int h) => Task.FromResult<string?>(file);
            AddCard(key, img, Path.GetFileName(file), "", Resolve);
            await ApplyAsync(key, Path.GetFileName(file), Resolve);
        }, true);
        pick.Margin = new Thickness(0);
        pick.HorizontalAlignment = HorizontalAlignment.Left;
        box.Children.Add(pick);
        Intro(CardOf(box));
    }

    // ---------------------------------------------------------------- comum
    /// <summary>Cartão como o da biblioteca de jogos: a imagem inteira, o nome embaixo e o botão Aplicar. Clicar em qualquer parte aplica.</summary>
    private void AddCard(string key, ImageSource source, string title, string detail, Func<int, int, Task<string?>> resolve)
    {
        var card = new Button { Cursor = System.Windows.Input.Cursors.Hand, Padding = new Thickness(0), Style = (Style)FindResource("GhostButton") };
        System.Windows.Automation.AutomationProperties.SetName(card, "Aplicar " + title);
        var picture = new Border { CornerRadius = new CornerRadius(13, 13, 0, 0), Background = new ImageBrush(source) { Stretch = Stretch.UniformToFill } };

        var foot = new DockPanel { Margin = new Thickness(12, 8, 10, 10), LastChildFill = true };
        var label = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold };
        var pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 5, 12, 5), VerticalAlignment = VerticalAlignment.Center, Child = label };
        DockPanel.SetDock(pill, Dock.Right);
        foot.Children.Add(pill);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brush("TextBrush") });
        if (detail.Length > 0) text.Children.Add(new TextBlock { Text = detail, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brush("MutedBrush") });
        foot.Children.Add(text);

        void State(string s)
        {
            bool on = s == "Em uso";
            label.Text = s;
            label.Foreground = on ? Brush("OkBrush") : Brushes.Black;
            pill.Background = on ? Brush("Surface2Brush") : new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
        }
        State(_applied == key ? "Em uso" : "Aplicar");
        _labels[key] = State;
        // o botão centraliza o conteúdo: a largura acompanha o cartão e a imagem fica sempre em 16:9
        var inside = new StackPanel { Children = { picture, foot } };
        void Fit(double width) { inside.Width = Math.Max(1, width - 2); picture.Height = Math.Round(inside.Width * 9 / 16); }
        Fit(_grid.MinItemWidth);
        card.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(e.NewSize.Width); };
        card.Content = inside;
        card.Click += async (_, _) => await ApplyAsync(key, title, resolve);
        _grid.Children.Add(card);
    }

    /// <summary>Guarda o papel de cada monitor antes da primeira troca (o "Voltar o de antes").</summary>
    private void RememberCurrent(IEnumerable<WallpaperMonitor> monitors)
    {
        var s = AppServices.Settings;
        bool changed = false;
        foreach (var m in monitors)
        {
            if (s.WallpaperBefore.ContainsKey(m.Id)) continue;
            var (path, position) = DesktopWallpaper.Current(m.Id);
            if (string.IsNullOrEmpty(path) || path.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)) continue;
            if (s.WallpaperBefore.Count == 0) s.WallpaperBeforeFit = (int)WallpaperFitText.FromPosition(position);
            s.WallpaperBefore[m.Id] = path;
            changed = true;
        }
        if (changed) s.Save();
    }

    private async Task RestoreAsync()
    {
        if (_applying) return;
        var s = AppServices.Settings;
        var fit = (WallpaperFit)Math.Clamp(s.WallpaperBeforeFit, 0, 5);
        var saved = s.WallpaperBefore.Where(p => File.Exists(p.Value)).ToList();
        if (saved.Count == 0) { SetStatus("A imagem de antes não está mais no PC.", "WarnBrush"); return; }
        bool ok = await Task.Run(() => saved.Select(p => DesktopWallpaper.Apply(p.Value, fit, p.Key)).ToList().All(x => x));
        if (!ok) { SetStatus("O Windows não aceitou trocar o papel de parede.", "BadBrush"); return; }
        s.WallpaperBefore.Clear();
        s.Save();
        SetApplied("");
        BuildTop();
        SetStatus("Pronto: o papel de parede de antes voltou.", "OkBrush");
    }

    private void SetApplied(string key)
    {
        _applied = key;
        foreach (var (k, state) in _labels) state(k == key ? "Em uso" : "Aplicar");
    }

    private async Task ApplyAsync(string key, string name, Func<int, int, Task<string?>> resolve)
    {
        if (_applying) return;
        _applying = true;
        if (_labels.TryGetValue(key, out var busy)) busy("Aplicando...");
        SetStatus($"Aplicando \"{name}\"...");
        bool ok = false;
        try
        {
            // as galerias preenchem a tela sem deformar; o modo escolhido vale para as imagens do PC
            var fit = key.StartsWith("pc:", StringComparison.Ordinal) ? _fit : WallpaperFit.Fill;
            var targets = _monitors.Where(m => m.Width > 0 && m.Height > 0 && (_targetMonitorId is null || fit == WallpaperFit.Span || m.Id == _targetMonitorId)).ToList();
            await Task.Run(() => RememberCurrent(targets));
            if (targets.Count == 0 || fit == WallpaperFit.Span)
            {
                var best = targets.OrderByDescending(m => (long)m.Width * m.Height).FirstOrDefault();
                string? file = await resolve(best?.Width ?? 1920, best?.Height ?? 1080);
                ok = file is not null && File.Exists(file) && await Task.Run(() => DesktopWallpaper.Apply(file, fit));
            }
            else
            {
                // cada monitor recebe a versão no formato dele (ex.: ultrawide deitado e vertical em pé)
                ok = true;
                foreach (var m in targets)
                {
                    string? file = await resolve(m.Width, m.Height);
                    ok &= file is not null && File.Exists(file) && await Task.Run(() => DesktopWallpaper.Apply(file, fit, m.Id));
                }
            }
            SetStatus(ok ? $"Pronto: \"{name}\" está na sua área de trabalho." : "O Windows não aceitou trocar o papel de parede.", ok ? "OkBrush" : "BadBrush");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            SetStatus("Não foi possível aplicar: " + ex.Message, "BadBrush");
        }
        finally
        {
            _applying = false;
            SetApplied(ok ? key : _applied);
            BuildTop();
        }
    }
}
