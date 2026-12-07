using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace MBExtreme.UI.Controls;

/// <summary>"Saiba mais" no fim da frase do topo: a explicação longa fica escondida até a pessoa clicar.</summary>
internal static class SaibaMais
{
    /// <summary>Põe o link no fim de <paramref name="description"/> e devolve o texto extra (escondido) para entrar logo abaixo.</summary>
    public static TextBlock Attach(TextBlock description, string more, Thickness margin)
    {
        var muted = (Brush)Application.Current.FindResource("MutedBrush");
        var extra = new TextBlock
        {
            Text = more, FontSize = description.FontSize, TextWrapping = TextWrapping.Wrap, Foreground = muted, Margin = margin, Visibility = Visibility.Collapsed,
        };
        var label = new Run("Saiba mais");
        var link = new Hyperlink(label)
        {
            Foreground = (Brush)Application.Current.FindResource("AccentBrush"), TextDecorations = null, Cursor = System.Windows.Input.Cursors.Hand,
        };
        link.Click += (_, _) =>
        {
            bool open = extra.Visibility != Visibility.Visible;
            extra.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            label.Text = open ? "Mostrar menos" : "Saiba mais";
        };
        description.Inlines.Add(new Run(" "));
        description.Inlines.Add(link);
        return extra;
    }
}
