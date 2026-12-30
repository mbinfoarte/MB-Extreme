using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MBExtreme.Core.Setup;

namespace MBExtreme.Installer;

/// <summary>Desenha o gabinete do <see cref="PcBuildScene"/> e avança a animação (cerca de 30 quadros por segundo).</summary>
internal sealed class PcBuildView : FrameworkElement
{
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<uint, SolidColorBrush> _brushes = new();
    private double _last;
    private double _power;
    private bool _on;

    public SmoothProgress Progress { get; } = new();

    /// <summary>Avisa a janela a cada quadro, para a porcentagem e a lista de peças andarem junto com o desenho.</summary>
    public event Action? Frame;

    /// <summary>Falso quando a pessoa desligou as animações do Windows: a tela só muda quando a instalação anda.</summary>
    public bool Animated { get; } = SystemParameters.ClientAreaAnimation;

    public PcBuildView()
    {
        Width = PcBuildScene.Width;
        Height = PcBuildScene.Height;
        Loaded += (_, _) => CompositionTarget.Rendering += Tick;
        Unloaded += (_, _) => CompositionTarget.Rendering -= Tick;
    }

    /// <summary>Tudo montado: o PC liga.</summary>
    public void PowerOn() => _on = true;

    /// <summary>Espera o desenho chegar em 100% (a cópia pode ter terminado antes).</summary>
    public async Task FinishAsync()
    {
        for (int i = 0; i < 120 && IsLoaded && Progress.Shown < 100; i++) await Task.Delay(30);
        Progress.Jump();
        Frame?.Invoke();
    }

    /// <summary>Mostra um momento parado (fotos para conferir a tela).</summary>
    internal void Freeze(double percent, bool on)
    {
        CompositionTarget.Rendering -= Tick;
        Progress.Report(percent, percent < 100 ? "Copiando os arquivos" : "Pronto");
        Progress.Jump();
        _power = on ? 1 : 0;
        Frame?.Invoke();
        InvalidateVisual();
    }

    private void Tick(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds, step = now - _last;
        if (step < .03) return;
        _last = now;
        double shown = Progress.Shown, power = _power;
        if (Animated) Progress.Step(Math.Min(step, .1)); else Progress.Jump();
        if (_on) _power = Animated ? Math.Min(1, _power + step * 2) : 1;
        // parado no começo ou sem animação: não gasta o processador à toa
        bool moving = Animated && Progress.Shown > 0;
        if (!moving && shown == Progress.Shown && power == _power) return;
        Frame?.Invoke();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        foreach (var s in PcBuildScene.Build(Progress.Shown, _power, Animated ? _clock.Elapsed.TotalSeconds : 0))
        {
            var fill = s.Fill >> 24 == 0 ? null : Brush(s.Fill);
            Pen? pen = null;
            if (s.Stroke >> 24 != 0)
            {
                pen = new Pen(Brush(s.Stroke), s.Thickness) { LineJoin = PenLineJoin.Round };
                if (s.Dashed) pen.DashStyle = new DashStyle([3, 3], 0);
                pen.Freeze();
            }
            switch (s.Kind)
            {
                case PcShapeKind.Rect:
                    dc.DrawRoundedRectangle(fill, pen, new Rect(s.X, s.Y, s.Width, s.Height), s.Radius, s.Radius);
                    break;
                case PcShapeKind.Circle:
                    dc.DrawEllipse(fill, pen, new Point(s.X, s.Y), s.Radius, s.Radius);
                    break;
                case PcShapeKind.Glow:
                    var center = ToColor(s.Fill);
                    var glow = new RadialGradientBrush(center, Color.FromArgb(0, center.R, center.G, center.B));
                    glow.Freeze();
                    dc.DrawEllipse(glow, null, new Point(s.X, s.Y), s.Radius, s.Radius);
                    break;
                case PcShapeKind.Poly:
                    var shape = new StreamGeometry();
                    using (var g = shape.Open())
                    {
                        g.BeginFigure(new Point(s.Points[0], s.Points[1]), fill is not null, s.Closed);
                        for (int i = 2; i < s.Points.Length; i += 2) g.LineTo(new Point(s.Points[i], s.Points[i + 1]), true, true);
                    }
                    shape.Freeze();
                    dc.DrawGeometry(fill, pen, shape);
                    break;
                case PcShapeKind.Text:
                    var text = new FormattedText(s.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, s.Radius, fill, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(text, new Point(s.X - text.Width / 2, s.Y - text.Height / 2));
                    break;
            }
        }
    }

    private static Color ToColor(uint c) => Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);

    private SolidColorBrush Brush(uint color)
    {
        if (_brushes.TryGetValue(color, out var brush)) return brush;
        if (_brushes.Count > 2000) _brushes.Clear();
        brush = new SolidColorBrush(ToColor(color));
        brush.Freeze();
        return _brushes[color] = brush;
    }
}
