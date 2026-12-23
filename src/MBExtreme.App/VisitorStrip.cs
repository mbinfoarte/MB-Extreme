using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MBExtreme.UI;

/// <summary>
/// Faixa do modo visitante no rodapé da janela (quem pulou o cadastro): "Modo visitante · Crie sua conta grátis e ganhe 3 dias do
/// plano Gamer", com Criar conta grátis e Entrar. Some sozinha quando a conta entra. Depois de 10 minutos de uso (no máximo 1 vez por
/// dia) aparece também o aviso "Gostou do MB Extreme?", com Criar conta grátis e Depois.
/// </summary>
internal sealed class VisitorStrip
{
    private const double Height = 46;
    private readonly ContentControl _content;
    private readonly Border _bar;
    private readonly Border _reminder;
    private readonly DateTime _started = DateTime.Now;
    private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };

    public VisitorStrip(Grid host, ContentControl content)
    {
        _content = content;
        var yellow = Color.FromRgb(0xFF, 0xC4, 0x00);
        var create = new Button
        {
            Content = "Criar conta grátis", Padding = new Thickness(16, 5, 16, 5), Margin = new Thickness(16, 0, 0, 0), FontWeight = FontWeights.Bold,
            Background = new SolidColorBrush(yellow), Foreground = Brushes.Black, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
        };
        create.Click += (_, _) => SignIn(signUp: true);
        var enter = new Button
        {
            Content = "Entrar", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), FontWeight = FontWeights.SemiBold,
            Background = Brushes.Transparent, Foreground = new SolidColorBrush(yellow), BorderBrush = new SolidColorBrush(yellow), BorderThickness = new Thickness(1),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        enter.Click += (_, _) => SignIn(signUp: false);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = new SolidColorBrush(yellow), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        row.Children.Add(new TextBlock { Text = "MODO VISITANTE", FontWeight = FontWeights.ExtraBold, FontSize = 13, Foreground = new SolidColorBrush(yellow), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = "Crie sua conta grátis e ganhe 3 dias do plano Gamer", FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        row.Children.Add(create);
        row.Children.Add(enter);
        _bar = new Border
        {
            Height = Height, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0B, 0x0B, 0x0D)), BorderBrush = new SolidColorBrush(yellow), BorderThickness = new Thickness(1.5),
            Child = row, Visibility = Visibility.Collapsed,
        };
        Grid.SetColumn(_bar, 1);
        Panel.SetZIndex(_bar, 6);
        host.Children.Add(_bar);

        _reminder = BuildReminder(yellow);
        Grid.SetColumn(_reminder, 1);
        Panel.SetZIndex(_reminder, 7);
        host.Children.Add(_reminder);
        _timer.Tick += (_, _) => CheckReminder();
        _timer.Start();
        AppServices.License.Changed += (_, _) => _bar.Dispatcher.BeginInvoke(new Action(Update));
        Update();
    }

    /// <summary>Abre a janela de conta (criar ou entrar). A janela principal se atualiza sozinha quando a licença muda.</summary>
    public static void SignIn(bool signUp) => Login.LoginWindow.Prompt(Application.Current.MainWindow, signUp);

    private Border BuildReminder(Color yellow)
    {
        var title = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
        title.Inlines.Add("Gostou do ");
        title.Inlines.Add(new System.Windows.Documents.Run("MB Extreme") { Foreground = new SolidColorBrush(yellow) });
        title.Inlines.Add("?");
        var create = new Button
        {
            Content = "Criar conta grátis", Padding = new Thickness(14, 6, 14, 6), FontWeight = FontWeights.Bold, Cursor = System.Windows.Input.Cursors.Hand,
            Background = new SolidColorBrush(yellow), Foreground = Brushes.Black, BorderThickness = new Thickness(0),
        };
        create.Click += (_, _) => { HideReminder(); SignIn(signUp: true); };
        var later = new Button
        {
            Content = "Depois", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.Transparent, Foreground = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x5C)), BorderThickness = new Thickness(1),
        };
        later.Click += (_, _) => HideReminder();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(create);
        buttons.Children.Add(later);
        var body = new StackPanel();
        body.Children.Add(title);
        body.Children.Add(new TextBlock
        {
            Text = "Crie sua conta grátis e ganhe 3 dias do plano Gamer. Leva 1 minuto.", FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xC9, 0xCF)), Margin = new Thickness(0, 0, 0, 12),
        });
        body.Children.Add(buttons);
        return new Border
        {
            Width = 320, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 18, Height + 18),
            Padding = new Thickness(16, 14, 16, 14), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(yellow),
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x19)), Child = body, Visibility = Visibility.Collapsed,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = 0.7 },
        };
    }

    /// <summary>Sem conta há 10 minutos e o aviso ainda não apareceu hoje: mostra e guarda o dia.</summary>
    private void CheckReminder()
    {
        var settings = AppServices.Settings;
        var now = DateTime.Now;
        if (_reminder.Visibility == Visibility.Visible || !MBExtreme.Core.Licensing.AccountReminder.ShouldShow(AppServices.License.IsVisitor, _started, now, settings.AccountReminderDay)) return;
        settings.AccountReminderDay = MBExtreme.Core.Licensing.AccountReminder.Day(now);
        settings.Save();
        _reminder.Visibility = Visibility.Visible;
        Motion.Enter(_reminder, fromY: 14);
    }

    private void HideReminder() => _reminder.Visibility = Visibility.Collapsed;

    private void Update()
    {
        bool on = AppServices.License.IsVisitor;
        if (!on) HideReminder();
        if ((_bar.Visibility == Visibility.Visible) == on) return;
        _bar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        var m = _content.Margin;
        _content.Margin = new Thickness(m.Left, m.Top, m.Right, on ? Height + 12 : 0);
    }
}
