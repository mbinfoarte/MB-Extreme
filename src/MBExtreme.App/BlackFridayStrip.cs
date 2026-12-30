using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.Core.Licensing;
using MBExtreme.Core.Notices;

namespace MBExtreme.UI;

/// <summary>
/// Faixa das promoções no rodapé da janela (mesmas datas do site): texto, contagem regressiva e "Aproveitar" (abre os planos no site).
/// Black Friday: preto e amarelo, só para quem está no grátis, no teste ou no plano mensal. Natal: vermelho e dourado, com o trenó e as
/// renas na faixa, pisca-pisca no alto da janela e um cartão "+3 meses" no menu (todos com conta veem). Fechar no ✕ esconde até a próxima
/// etapa. Verão: pôr do sol com ondas, o sol girando e o PC de férias, mais um cartão no menu (mesma regra da Black Friday). Também põe um aviso no sino (e no Windows, se ligado) uma vez por etapa. Fora das datas não aparece nada.
/// </summary>
internal sealed class BlackFridayStrip
{
    private const double Height = 46;
    private readonly ContentControl _content;
    private readonly Border _bar;
    private readonly TextBlock _title = new() { FontWeight = FontWeights.ExtraBold, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00)), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _text = new() { FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    private readonly TextBlock _left = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xBA)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Image _sleigh = new() { Source = Controls.XmasArt.Sleigh(3), Height = 34, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock _icon;
    private readonly FrameworkElement _lights;
    private readonly Border _sideCard;
    private readonly Image _pc = new() { Source = Controls.SummerArt.Vacation(false), Height = 38, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly RotateTransform _sunSpin = new();
    private readonly Image _sun;
    private readonly Canvas _waves;
    private readonly TranslateTransform _wavesMove;
    private readonly Border _summerCard;
    private string? _theme;
    /// <summary>Só para as fotos das telas (CI): mostra a campanha desta data, sem gravar aviso nem depender da conta.</summary>
    internal static DateTimeOffset? PreviewAt { get; set; }
    private PromoStep? _step;
    private int _checks;
    private static string DismissFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "black-friday-fechada.txt");

    public BlackFridayStrip(Grid host, ContentControl content)
    {
        _content = content;
        var yellow = Color.FromRgb(0xFF, 0xC4, 0x00);
        var go = new Button
        {
            Content = "Aproveitar", Style = (Style)Application.Current.FindResource("PrimaryButton"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(16, 5, 16, 5), Margin = new Thickness(16, 0, 0, 0), FontWeight = FontWeights.Bold,
            Background = new SolidColorBrush(yellow), Foreground = Brushes.Black, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
        };
        go.Click += (_, _) => Open(MBExtreme.Core.AppInfo.SiteUrl + BlackFriday.SitePath);
        var close = new Button
        {
            Content = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(10, 0, 0, 0),
            Background = Brushes.Transparent, Foreground = Brushes.WhiteSmoke, VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(0), ToolTip = "Fechar até a próxima etapa", Cursor = System.Windows.Input.Cursors.Hand,
        };
        close.Click += (_, _) => Dismiss();
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _icon = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = new SolidColorBrush(yellow), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        row.Children.Add(_sleigh);
        row.Children.Add(_pc);
        _sun = new Image { Source = Controls.SummerArt.Sun(), Width = 28, Height = 28, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _sunSpin, Visibility = Visibility.Collapsed };
        row.Children.Add(_sun);
        row.Children.Add(_icon);
        row.Children.Add(_title);
        row.Children.Add(_text);
        row.Children.Add(_left);
        row.Children.Add(go);
        row.Children.Add(close);
        _waves = Controls.SummerArt.Waves(out _wavesMove);
        _waves.Visibility = Visibility.Collapsed;
        var scene = new Grid();
        scene.Children.Add(_waves);
        scene.Children.Add(row);
        scene.SizeChanged += (_, e) => scene.Clip = new RectangleGeometry(new Rect(e.NewSize), 10.5, 10.5);   // as ondas acompanham os cantos redondos
        _bar = new Border
        {
            Height = Height, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0B, 0x0B, 0x0D)), BorderBrush = new SolidColorBrush(yellow), BorderThickness = new Thickness(1.5),
            Child = scene, Visibility = Visibility.Collapsed,
        };
        Grid.SetColumn(_bar, 1);
        Panel.SetZIndex(_bar, 5);
        host.Children.Add(_bar);

        // Natal: pisca-pisca no alto da área das telas e o cartão "+3 meses" no menu (escondidos fora da campanha)
        _lights = Controls.XmasArt.Lights();
        _lights.VerticalAlignment = VerticalAlignment.Top;
        _lights.Margin = new Thickness(6, 1, 18, 0);
        _lights.Visibility = Visibility.Collapsed;
        Grid.SetColumn(_lights, 1);
        Panel.SetZIndex(_lights, 4);
        host.Children.Add(_lights);
        // as luzes param antes do sino e dos botões da janela (a largura deles muda com o sino)
        if (host.FindName("CaptionButtons") is FrameworkElement caption)
            caption.SizeChanged += (_, e) => _lights.Margin = new Thickness(6, 1, e.NewSize.Width + 14, 0);
        _sideCard = SideCard();
        _summerCard = SummerCard();
        if (host.FindName("ProfileCard") is FrameworkElement profile && profile.Parent is Panel side) { side.Children.Insert(0, _sideCard); side.Children.Insert(0, _summerCard); }
        // o sol e as ondas param quando a janela perde o foco (jogo aberto, por exemplo)
        if (Application.Current is { } app) { app.Activated += (_, _) => Animate(true); app.Deactivated += (_, _) => Animate(false); }
        _tick.Tick += (_, _) => Tick();
        _tick.Start();
        Tick();
    }

    private void Tick()
    {
        var now = PreviewAt ?? DateTimeOffset.Now;
        if (_checks++ % 30 == 0) Evaluate(now);   // a cada 30 s: entra, troca de etapa e sai sozinha
        if (_step is not null) _left.Text = "acaba em " + BlackFriday.Countdown(_step, now);
    }

    private void Evaluate(DateTimeOffset now)
    {
        var step = BlackFriday.Active(now);
        var license = AppServices.License;
        var status = license.Status;
        bool paid = LicenseExpiry.IsPro(status) && status.Payload?.Status != "trialing" && !license.Trial.Active;
        bool eligible = step is not null && !license.IsVisitor && BlackFriday.ShouldShow(step, paid, status.Payload?.PeriodEnd, status.NoEndDate, now);
        bool preview = PreviewAt is not null;
        if (eligible && !preview)
            AppServices.Notices.Add(new Notice(BlackFriday.NoticeId(step!), NoticeKind.News, step!.NoticeTitle,
                step.NoticeText, DateTime.Now, PageKey: "license"));
        SetDecor(step?.Natal == true && !license.IsVisitor);
        _summerCard.Visibility = step?.Verao == true && (eligible || preview) ? Visibility.Visible : Visibility.Collapsed;
        _step = preview || (eligible && !Dismissed(step!)) ? step : null;
        if (_step is not null)
        {
            _title.Text = _step.Label.ToUpperInvariant();
            _text.Text = _step.StripText;
            ApplyTheme(_step);
        }
        SetVisible(_step is not null);
    }

    /// <summary>Cartão de Natal no menu: "Indique um amigo e ganhe +3 meses" (abre Conta e licença, onde fica o Indique um amigo).</summary>
    private static Border SideCard()
    {
        var gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brushes.White, Margin = new Thickness(0, 3, 0, 0) };
        text.Inlines.Add(new System.Windows.Documents.Run("Indique um amigo e ganhe "));
        text.Inlines.Add(new System.Windows.Documents.Run("+3 meses") { Foreground = gold, FontWeight = FontWeights.Bold });
        text.Inlines.Add(new System.Windows.Documents.Run(" no plano anual."));
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "🎅 Natal MB Extreme", FontWeight = FontWeights.Bold, FontSize = 12, Foreground = Brushes.White });
        panel.Children.Add(text);
        panel.Children.Add(new Image { Source = Controls.XmasArt.Sleigh(3), Height = 24, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) });
        var card = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), Cursor = System.Windows.Input.Cursors.Hand,
            Background = new LinearGradientBrush(Color.FromRgb(0x7A, 0x0A, 0x14), Color.FromRgb(0xE1, 0x1D, 0x2E), 45), Child = panel,
            Visibility = Visibility.Collapsed, ToolTip = "Abrir Indique um amigo (em Conta e licença)",
        };
        System.Windows.Automation.AutomationProperties.SetName(card, "Natal: indique um amigo e ganhe 3 meses");
        card.MouseLeftButtonUp += (_, _) => MainWindow.Current?.Go("license");
        return card;
    }

    /// <summary>Visual da campanha: Natal em vermelho e dourado com o trenó; verão no pôr do sol com ondas; Black Friday em preto e amarelo.</summary>
    private void ApplyTheme(PromoStep step)
    {
        bool natal = step.Natal, verao = step.Verao;
        string theme = natal ? "natal" : verao ? "verao" : "bf";
        if (_theme == theme) return;
        _theme = theme;
        _bar.Background = natal
            ? new LinearGradientBrush(new GradientStopCollection { new(Color.FromRgb(0x5A, 0x07, 0x10), 0), new(Color.FromRgb(0xC8, 0x10, 0x2E), 0.5), new(Color.FromRgb(0x5A, 0x07, 0x10), 1) }, 0)
            : verao
            ? new LinearGradientBrush(new GradientStopCollection { new(Color.FromRgb(0x1C, 0x10, 0x03), 0), new(Color.FromRgb(0x8A, 0x3A, 0x00), 0.6), new(Color.FromRgb(0xB8, 0x5C, 0x00), 1) }, 0)
            : new SolidColorBrush(Color.FromArgb(0xF2, 0x0B, 0x0B, 0x0D));
        _pc.Visibility = _sun.Visibility = _waves.Visibility = verao ? Visibility.Visible : Visibility.Collapsed;
        _sleigh.Visibility = natal ? Visibility.Visible : Visibility.Collapsed;
        _icon.Visibility = natal || verao ? Visibility.Collapsed : Visibility.Visible;
        _left.Foreground = natal || verao ? new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF)) : new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xBA));
    }

    /// <summary>Enfeites de Natal fora da faixa (pisca-pisca e cartão do menu): ficam durante toda a campanha, mesmo com a faixa fechada.</summary>
    private void SetDecor(bool on)
    {
        _lights.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _sideCard.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetVisible(bool on)
    {
        if ((_bar.Visibility == Visibility.Visible) == on) return;
        _bar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Animate(on && (PreviewAt is not null || Application.Current?.MainWindow?.IsActive == true));
        var m = _content.Margin;
        _content.Margin = new Thickness(m.Left, m.Top, m.Right, on ? Height + 12 : 0);
    }

    private void Animate(bool on) =>
        Controls.SummerArt.Animate(_sunSpin, _wavesMove, on && _step?.Verao == true && Motion.Enabled);

    /// <summary>Cartão de verão no menu: o desconto e o PC de férias (abre os planos no site).</summary>
    private static Border SummerCard()
    {
        var gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brushes.White, Margin = new Thickness(0, 3, 0, 0) };
        text.Inlines.Add(new System.Windows.Documents.Run("20% OFF") { Foreground = gold, FontWeight = FontWeights.Bold });
        text.Inlines.Add(new System.Windows.Documents.Run(" no plano de 1 ano, até 31/01."));
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Verão MB Extreme", FontWeight = FontWeights.Bold, FontSize = 12, Foreground = Brushes.White });
        panel.Children.Add(text);
        panel.Children.Add(new Image { Source = Controls.SummerArt.Vacation(true), Height = 64, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
        var card = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), Cursor = System.Windows.Input.Cursors.Hand,
            Background = new LinearGradientBrush(Color.FromRgb(0x2A, 0x16, 0x03), Color.FromRgb(0xB8, 0x5C, 0x00), 60), Child = panel,
            Visibility = Visibility.Collapsed, ToolTip = "Ver os planos no site",
        };
        System.Windows.Automation.AutomationProperties.SetName(card, "Verão: 20% de desconto no plano de 1 ano. Ver os planos no site");
        card.MouseLeftButtonUp += (_, _) => Open(MBExtreme.Core.AppInfo.SiteUrl + BlackFriday.SitePath);
        return card;
    }

    private static bool Dismissed(PromoStep step)
    {
        try { return File.Exists(DismissFile) && File.ReadAllText(DismissFile).Trim() == BlackFriday.NoticeId(step); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private void Dismiss()
    {
        if (_step is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DismissFile)!);
            File.WriteAllText(DismissFile, BlackFriday.NoticeId(_step));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _step = null;
        SetVisible(false);
    }

    private static void Open(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
