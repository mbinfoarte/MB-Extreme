using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MBExtreme.UI.Controls;

/// <summary>
/// Linhas das listas de Limpeza, Otimizações e Pós-formatação: marcação à esquerda, título com selos (Seguro, Moderado, Avançado,
/// Recomendado...), descrição, aviso e o que fica à direita (tamanho, situação ou interruptor).
/// </summary>
public static class ItemRows
{
    private static Brush B(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>Selo pequeno com borda na cor do texto.</summary>
    public static Border Seal(string text, string brushKey)
    {
        var brush = B(brushKey);
        return new Border
        {
            Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(7, 0, 7, 1), CornerRadius = new CornerRadius(8),
            BorderBrush = brush, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontSize = 10.5, Foreground = brush },
        };
    }

    public static string LevelBrush(int level) => level switch { 0 => "OkBrush", 1 => "WarnBrush", _ => "BadBrush" };

    /// <summary>Monta a linha. <paramref name="note"/> sai em amarelo quando <paramref name="warn"/>.</summary>
    public static Border Row(UIElement? lead, string title, IEnumerable<Border> seals, string description, string note, bool warn,
        UIElement? right, string? hint = null, bool highlighted = false, double opacity = 1)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (lead is FrameworkElement fe)
        {
            fe.VerticalAlignment = VerticalAlignment.Center;
            fe.Margin = new Thickness(0, 0, 12, 0);
            grid.Children.Add(lead);
        }

        var text = new StackPanel();
        var head = new WrapPanel();
        head.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        foreach (var seal in seals) head.Children.Add(seal);
        text.Children.Add(head);
        if (description.Length > 0)
            text.Children.Add(new TextBlock { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = B("MutedBrush"), Margin = new Thickness(0, 2, 0, 0) });
        if (note.Length > 0)
            text.Children.Add(new TextBlock { Text = note, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = B(warn ? "WarnBrush" : "MutedBrush"), Margin = new Thickness(0, 2, 0, 0) });
        if (!string.IsNullOrEmpty(hint))
            text.Children.Add(new TextBlock { Text = hint, FontSize = 10.5, Foreground = B("MutedBrush"), Opacity = 0.8, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        if (right is FrameworkElement r)
        {
            r.VerticalAlignment = VerticalAlignment.Center;
            r.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(r, 2);
            grid.Children.Add(r);
        }

        return new Border
        {
            Background = B("SurfaceBrush"), BorderBrush = highlighted ? B("AccentBrush") : B("BorderBrush"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 0, 6), Child = grid, Opacity = opacity,
        };
    }

    /// <summary>Título de grupo com a barrinha amarela e a contagem.</summary>
    public static Border GroupHeader(string title, string count) => new()
    {
        BorderBrush = B("AccentBrush"), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 0, 0, 0), Margin = new Thickness(0, 16, 0, 8),
        Child = new TextBlock
        {
            FontSize = 14.5, FontWeight = FontWeights.SemiBold,
            Inlines = { new System.Windows.Documents.Run(title), new System.Windows.Documents.Run(count.Length > 0 ? "  ·  " + count : "") { Foreground = B("MutedBrush"), FontWeight = FontWeights.Normal } },
        },
    };

    /// <summary>Tamanho em B, KB, MB ou GB.</summary>
    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} B",
    };
}
