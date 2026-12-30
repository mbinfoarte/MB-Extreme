using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Apps;

namespace MBExtreme.UI.Controls;

/// <summary>Uma linha do quadro "Instalando": o programa, a barra do download e a barra da instalação, cada uma de 0 a 100%.</summary>
internal sealed class InstallProgressCard : Border
{
    /// <summary>Nome da fase, porcentagem e uma barra que enche da esquerda para a direita.</summary>
    private sealed class Bar : StackPanel
    {
        private readonly TextBlock _text = new() { FontSize = 11.5, Foreground = Res("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly ColumnDefinition _done = new() { Width = new GridLength(0, GridUnitType.Star) };
        private readonly ColumnDefinition _left = new() { Width = new GridLength(100, GridUnitType.Star) };
        private readonly Border _fill = new() { CornerRadius = new CornerRadius(3.5) };
        private readonly string _name;

        public Bar(string name)
        {
            _name = name;
            var track = new Grid();
            track.ColumnDefinitions.Add(_done);
            track.ColumnDefinitions.Add(_left);
            track.Children.Add(_fill);
            Children.Add(_text);
            Children.Add(new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), Child = track, Margin = new Thickness(0, 4, 0, 0) });
            Set(0, "", "MutedBrush");
        }

        public void Set(double percent, string note, string brush)
        {
            percent = Math.Clamp(percent, 0, 100);
            _done.Width = new GridLength(percent, GridUnitType.Star);
            _left.Width = new GridLength(100 - percent, GridUnitType.Star);
            _fill.Background = Res(brush);
            _text.Text = $"{_name} {percent:0}%" + (note.Length > 0 ? " · " + note : "");
            _text.Foreground = Res(percent >= 100 ? "OkBrush" : percent > 0 ? "TextBrush" : "MutedBrush");
            System.Windows.Automation.AutomationProperties.SetName(this, _text.Text);
        }
    }

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private readonly Bar _download = new("Download"), _install = new("Instalação");
    private readonly TextBlock _state = new() { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
    private bool _finished;

    public InstallProgressCard(FrameworkElement icon, string title)
    {
        icon.Width = icon.Height = 28;
        icon.Margin = new Thickness(0, 0, 10, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid();
        foreach (var width in new[] { GridLength.Auto, new GridLength(1.1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        name.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        name.Children.Add(_state);
        _download.VerticalAlignment = _install.VerticalAlignment = VerticalAlignment.Center;
        _download.Margin = new Thickness(0, 0, 16, 0);
        UIElement[] parts = { icon, name, _download, _install };
        for (int i = 0; i < parts.Length; i++) { Grid.SetColumn(parts[i], i); grid.Children.Add(parts[i]); }
        Child = grid;
        Padding = new Thickness(12, 8, 14, 9);
        Margin = new Thickness(0, 0, 0, 6);
        CornerRadius = new CornerRadius(10);
        BorderThickness = new Thickness(1);
        Background = Res("SurfaceBrush");
        Say("Na fila", "MutedBrush", "BorderBrush");
    }

    private void Say(string text, string brush, string border)
    {
        _state.Text = text;
        _state.ToolTip = text;
        _state.Foreground = Res(brush);
        BorderBrush = Res(border);
    }

    public void Show(InstallProgress p)
    {
        if (_finished) return;   // um aviso atrasado não desfaz o resultado
        switch (p.Phase)
        {
            case InstallPhase.Preparing:
                Say(p.Detail.Length > 0 ? p.Detail : "Procurando a versão mais nova...", "TextBrush", "AccentBrush");
                break;
            case InstallPhase.Downloading:
                Say("Baixando...", "TextBrush", "AccentBrush");
                _download.Set(p.Percent ?? 0, p.Detail, "AccentBrush");
                _install.Set(0, "", "MutedBrush");
                break;
            case InstallPhase.Waiting:
                Say("Baixado. Esperando a vez de instalar.", "MutedBrush", "BorderBrush");
                _download.Set(100, "", "OkBrush");
                break;
            case InstallPhase.Installing:
                Say("Instalando...", "TextBrush", "AccentBrush");
                _download.Set(100, "", "OkBrush");
                _install.Set(p.Percent ?? 0, p.Estimated ? "estimado" : "", "AccentBrush");
                break;
        }
    }

    /// <summary>Fim: só aqui a instalação chega a 100%.</summary>
    public void Finish(bool ok, string message)
    {
        _finished = true;
        if (!ok) { Say("✖ " + message, "BadBrush", "BadBrush"); return; }
        _download.Set(100, "", "OkBrush");
        _install.Set(100, "", "OkBrush");
        Say("✔ " + message, "OkBrush", "OkBrush");
    }
}
