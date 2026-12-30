using System.Windows;
using System.Windows.Media;

namespace MBExtreme.UI.Controls;

/// <summary>Meia-lua da mira do mouse: azul (precisa) à esquerda, verde no meio e vermelho (rápida) à direita, com a bolinha no ponto atual.</summary>
internal sealed class AimGauge : FrameworkElement
{
    private const double MinCm = 12, MaxCm = 60;
    private double _cm;

    public AimGauge() { Width = 320; Height = 176; }

    /// <summary>Centímetros de mouse por volta (0 = sem valor).</summary>
    public void Show(double cm) { _cm = cm; InvalidateVisual(); }

    /// <summary>0 = o mais preciso (60 cm ou mais), 1 = o mais rápido (12 cm ou menos), em escala proporcional.</summary>
    private static double Position(double cm) => Math.Clamp(Math.Log(MaxCm / cm) / Math.Log(MaxCm / MinCm), 0, 1);

    protected override void OnRender(DrawingContext dc)
    {
        const double r = 142, w = 18;
        var c = new Point(ActualWidth / 2, ActualHeight - 16);
        Point At(double f) => new(c.X - r * Math.Cos(Math.PI * f), c.Y - r * Math.Sin(Math.PI * f));
        var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(c.X - r, 0), EndPoint = new Point(c.X + r, 0) };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x6C, 0xB6, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x35, 0xD6, 0x8D), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x6B, 0x6B), 1));
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(At(0), false, false);
            g.ArcTo(At(1), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, new Pen(brush, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geo);
        if (_cm > 0) dc.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 4), At(Position(_cm)), 13, 13);
    }
}
