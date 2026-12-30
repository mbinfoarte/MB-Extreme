using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MBExtreme.UI.Pages;

internal enum CloseChoice { Tray, Exit }

/// <summary>
/// Pergunta do primeiro clique no X: deixar o programa ao lado do relógio ou encerrar. Nos dois casos, o que já foi otimizado continua
/// valendo. Fechar a pergunta (Esc) cancela.
/// </summary>
internal sealed class CloseDialog : Window
{
    private readonly CheckBox _remember = new() { Content = new TextBlock { Text = "Lembrar minha escolha", Margin = new Thickness(7, 1, 0, 0) }, IsChecked = true, FontSize = 13, Margin = new Thickness(0, 14, 0, 0) };

    public CloseChoice? Choice { get; private set; }

    public bool Remember => _remember.IsChecked == true;

    public CloseDialog(Window owner)
    {
        Title = "MB Extreme";
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;
        Width = 460;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Res("BgBrush");
        Foreground = Res("TextBrush");

        var root = new StackPanel { Margin = new Thickness(22, 20, 22, 20) };
        root.Children.Add(new TextBlock { Text = "O que você quer fazer?", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
        var tray = Option("Deixar ao lado do relógio", "Recomendado. A janela some e o programa continua cuidando do PC.", true, CloseChoice.Tray);
        root.Children.Add(tray);
        root.Children.Add(Option("Encerrar agora", "Fecha de verdade. O que você otimizou continua valendo.", false, CloseChoice.Exit));
        System.Windows.Automation.AutomationProperties.SetName(_remember, "Lembrar minha escolha");
        _remember.Foreground = Res("TextBrush");
        root.Children.Add(_remember);
        root.Children.Add(new TextBlock { Text = "Para mudar depois: Acessibilidade, em Bandeja e widget.", FontSize = 12, Foreground = Res("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        Content = root;
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        Loaded += (_, _) => tray.Focus();
    }

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private Button Option(string title, string text, bool primary, CloseChoice choice)
    {
        var content = new StackPanel { Width = 376 };   // largura fixa: os dois textos ficam alinhados à esquerda
        content.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold });
        content.Children.Add(new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Opacity = 0.85, Margin = new Thickness(0, 3, 0, 0) });
        var b = new Button
        {
            Content = content, Style = (Style)Application.Current.FindResource(primary ? "PrimaryButton" : "GhostButton"), Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        System.Windows.Automation.AutomationProperties.SetName(b, title + ". " + text);
        b.Click += (_, _) => { Choice = choice; Close(); };
        return b;
    }
}
