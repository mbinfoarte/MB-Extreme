using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MBExtreme.Core.Recording;

namespace MBExtreme.UI.Pages;

/// <summary>"Saúde da live": quatro números sempre à vista enquanto grava ou está no ar (envio, quadros perdidos, codificador e FPS do jogo).</summary>
public sealed partial class StudioPage
{
    private readonly Border _healthPanel = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12) };
    private readonly (TextBlock Value, TextBlock Label)[] _healthCells = new (TextBlock, TextBlock)[4];

    private Border BuildHealthPanel()
    {
        var grid = new UniformGrid { Columns = 2 };
        string[] names = { "Envio", "Quadros perdidos", "Codificador", "Jogo" };
        for (int i = 0; i < 4; i++)
        {
            var value = new TextBlock { Text = "—", FontSize = 16, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var label = new TextBlock { Text = names[i], FontSize = 11, Foreground = Brush("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var stack = new StackPanel();
            stack.Children.Add(value);
            stack.Children.Add(label);
            grid.Children.Add(new Border
            {
                Child = stack, Background = Brush("Surface2Brush"), CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 6, 6, 6),
                Margin = new Thickness(i % 2 == 0 ? 0 : 3, i < 2 ? 0 : 3, i % 2 == 0 ? 3 : 0, i < 2 ? 3 : 0),
            });
            _healthCells[i] = (value, label);
        }
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Saúde da live", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Yellow, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(grid);
        _healthPanel.Child = panel;
        _healthPanel.Background = Brush("SurfaceBrush");
        _healthPanel.BorderBrush = Brush("BorderBrush");
        _healthPanel.BorderThickness = new Thickness(1);
        _healthPanel.CornerRadius = new CornerRadius(12);
        _healthPanel.Padding = new Thickness(10, 8, 10, 10);
        return _healthPanel;
    }

    /// <summary>Atualiza os quatro números (chamado a cada meio segundo com o estúdio ligado).</summary>
    private void RefreshHealthPanel()
    {
        var session = _studio.Session;
        _healthPanel.Visibility = Vis(session.IsRunning);
        if (!session.IsRunning || session.Request is not { } request) return;
        var p = session.Progress;

        // envio: taxa que está saindo, verde se perto do pedido
        double target = (_studio.Config?.BitrateMbps ?? 0) * 1000.0;
        bool live = request.Stream is not null;
        Set(0, $"{p.BitrateKbps / 1000:0.0} Mbps", live ? (session.StreamDropped ? "BadBrush" : target > 0 && p.BitrateKbps < target * 0.6 ? "WarnBrush" : "OkBrush") : "TextBrush",
            live ? "Envio da live" : "Gravando");

        // quadros perdidos: o total e a parte do total
        long total = (long)(p.Fps * p.Elapsed.TotalSeconds) + p.DroppedFrames;
        double share = total > 0 ? p.DroppedFrames * 100.0 / total : 0;
        Set(1, p.DroppedFrames == 0 ? "0" : $"{p.DroppedFrames} ({share:0.#}%)", p.DroppedFrames == 0 ? "OkBrush" : share < 1 ? "WarnBrush" : "BadBrush", "Quadros perdidos");

        // codificador: de quem é e se está dando conta
        string maker = request.Encoder.Kind switch
        {
            EncoderKind.Nvenc => "NVIDIA", EncoderKind.Amf => "AMD", EncoderKind.Qsv => "Intel", EncoderKind.MediaFoundation => "Windows", _ => "Processador",
        };
        bool keeping = p.Speed <= 0 || p.Speed >= 0.97;
        Set(2, maker, keeping ? (request.Encoder.Kind == EncoderKind.Software ? "WarnBrush" : "OkBrush") : "BadBrush", keeping ? "Codificador ok" : "Codificador lento");

        // FPS do jogo: só quando o contador de FPS do programa está ligado (não inventa número)
        if (AppServices.Overlay.IsMonitoring && AppServices.Overlay.Last is { Fps: > 0 } reading)
            Set(3, $"{reading.Fps:0} FPS", reading.Fps >= 55 ? "OkBrush" : reading.Fps >= 30 ? "WarnBrush" : "BadBrush", "Jogo agora");
        else
            Set(3, "—", "MutedBrush", "Jogo (ligue o FPS)");
    }

    private void Set(int cell, string value, string brush, string label)
    {
        var (v, l) = _healthCells[cell];
        if (v is null) return;
        v.Text = value;
        v.Foreground = Brush(brush);
        l.Text = label;
    }
}
