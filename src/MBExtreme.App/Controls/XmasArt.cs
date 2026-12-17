using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MBExtreme.UI.Controls;

/// <summary>
/// Desenhos de Natal do programa (os mesmos do site, feitos à mão): trenó com Papai Noel e renas, e pisca-pisca.
/// Tudo vira um <see cref="DrawingImage"/> congelado (desenha uma vez, não pesa na janela).
/// </summary>
internal static class XmasArt
{
    private static Brush B(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
    private static Pen P(Brush b, double w) { var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
    private static Geometry G(string data) => Geometry.Parse(data);

    private static void Reindeer(DrawingGroup g, double x, double y, double s, Brush c, bool phase, bool nose)
    {
        var d = new DrawingGroup { Transform = new TransformGroup { Children = { new ScaleTransform(s, s), new TranslateTransform(x, y) } } };
        d.Children.Add(new GeometryDrawing(c, null, new EllipseGeometry(new Point(55, 50), 30, 12.5)));
        d.Children.Add(new GeometryDrawing(c, null, G("M76 46 L88 22 L98 24 L86 52 Z")));
        d.Children.Add(new GeometryDrawing(c, null, new EllipseGeometry(new Point(99, 22), 11, 6.5) { Transform = new RotateTransform(14, 99, 22) }));
        d.Children.Add(new GeometryDrawing(c, null, G("M90 16 L86 9 L93 14 Z")));
        d.Children.Add(new GeometryDrawing(null, P(c, 2.6), G("M93 15 C90 6 86 1 79 -1 M87 7 L80 6 M90 11 L84 14 M96 14 C97 5 101 1 106 -1 M99 6 L104 7")));
        string legs = phase ? "M74 58 L92 74 M70 60 L84 80 M36 58 L16 70 M40 60 L26 80" : "M74 58 L96 66 M70 60 L90 74 M36 58 L12 64 M40 60 L20 72";
        d.Children.Add(new GeometryDrawing(null, P(c, 5.5), G(legs)));
        d.Children.Add(new GeometryDrawing(c, null, new EllipseGeometry(new Point(26, 43), 4.5, 4.5)));
        if (nose)
        {
            var red = B("#FF2A3D");
            d.Children.Add(new GeometryDrawing(B("#59FF2A3D"), null, new EllipseGeometry(new Point(110, 25), 9, 9)));
            d.Children.Add(new GeometryDrawing(red, null, new EllipseGeometry(new Point(110, 25), 4.2, 4.2)));
        }
        g.Children.Add(d);
    }

    private static void SleighBody(DrawingGroup g)
    {
        var gold = B("#FFC400");
        g.Children.Add(new GeometryDrawing(B("#8B5A2B"), null, new EllipseGeometry(new Point(22, 20), 13, 13)));
        g.Children.Add(new GeometryDrawing(B("#12924A"), null, new RectangleGeometry(new Rect(12, 2, 8, 10), 2, 2)));
        g.Children.Add(new GeometryDrawing(gold, null, new RectangleGeometry(new Rect(24, 0, 8, 12), 2, 2)));
        g.Children.Add(new GeometryDrawing(B("#E11D2E"), null, new EllipseGeometry(new Point(44, 22), 12, 12)));
        g.Children.Add(new GeometryDrawing(B("#F5C9A8"), null, new EllipseGeometry(new Point(48, 6), 7, 7)));
        g.Children.Add(new GeometryDrawing(Brushes.White, null, G("M41 8 Q48 22 56 8 Q52 16 48 16 Q44 16 41 8Z")));
        g.Children.Add(new GeometryDrawing(B("#E11D2E"), null, G("M40 3 Q46 -12 60 -4 L55 2 Z")));
        g.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(61, -4), 3.2, 3.2)));
        g.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(39, 1, 18, 4), 2, 2)));
        g.Children.Add(new GeometryDrawing(B("#B3121F"), P(gold, 2.5), G("M2 26 L66 26 Q78 26 76 44 L72 56 L12 56 Q2 56 2 26Z")));
        g.Children.Add(new GeometryDrawing(null, P(gold, 3.5), G("M-4 58 Q-6 68 6 68 L76 68 Q88 68 90 58 M18 56 L16 68 M60 56 L62 68")));
    }

    /// <summary>Trenó com Papai Noel puxado por <paramref name="reindeer"/> renas.</summary>
    public static DrawingImage Sleigh(int reindeer = 3)
    {
        var g = new DrawingGroup();
        double end = 96 + reindeer * 62;
        g.Children.Add(new GeometryDrawing(null, P(B("#FFC400"), 2), G($"M84 34 Q {end / 2 + 40} 52 {end} 40")));
        SleighBody(g);
        for (int i = 0; i < reindeer; i++)
        {
            bool last = i == reindeer - 1;
            Reindeer(g, 96 + i * 62, -6 - i * 9, 0.62, B(last ? "#C8813E" : "#A86A32"), i % 2 == 1, last);
        }
        var img = new DrawingImage(g);
        img.Freeze();
        return img;
    }

    /// <summary>Fio de pisca-pisca (largura fixa; o resto é cortado pela borda).</summary>
    public static FrameworkElement Lights(double width = 2200, double step = 34)
    {
        var canvas = new Canvas { Height = 18, ClipToBounds = true, IsHitTestVisible = false };
        string[] colors = { "#FF2A3D", "#FFC400", "#2BD46B", "#FFFFFF", "#3BA7FF" };
        var wire = new System.Text.StringBuilder("M0 2");
        int n = 0;
        for (double x = 0; x <= width; x += step, n++)
        {
            wire.Append(System.FormattableString.Invariant($" Q {x + step / 2} 10 {x + step} 2"));
            var c = B(colors[n % colors.Length]);
            var glow = new Ellipse { Width = 14, Height = 14, Fill = c, Opacity = 0.25 };
            Canvas.SetLeft(glow, x + step / 2 - 7); Canvas.SetTop(glow, 3);
            var bulb = new Ellipse { Width = 6, Height = 9, Fill = c };
            Canvas.SetLeft(bulb, x + step / 2 - 3); Canvas.SetTop(bulb, 6);
            canvas.Children.Add(glow);
            canvas.Children.Add(bulb);
        }
        canvas.Children.Insert(0, new Path { Data = G(wire.ToString()), Stroke = B("#3A3A3A"), StrokeThickness = 1.5 });
        return canvas;
    }
}
