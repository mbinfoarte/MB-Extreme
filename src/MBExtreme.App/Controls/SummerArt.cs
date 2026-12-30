using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MBExtreme.UI.Controls;

/// <summary>
/// Desenhos da promoção de verão (os mesmos do site, feitos à mão): sol, ondas e o PC de óculos escuros na espreguiçadeira.
/// Os desenhos parados viram <see cref="DrawingImage"/> congelado; só o sol e as ondas se mexem, e bem devagar.
/// </summary>
internal static class SummerArt
{
    private const double WaveStep = 80;

    private static Brush B(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
    private static Pen P(string hex, double w) { var p = new Pen(B(hex), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
    private static void Fill(DrawingGroup g, string hex, string data) => g.Children.Add(new GeometryDrawing(B(hex), null, Geometry.Parse(data)));
    private static void Line(DrawingGroup g, string hex, double w, string data) => g.Children.Add(new GeometryDrawing(null, P(hex, w), Geometry.Parse(data)));
    private static void Dot(DrawingGroup g, string hex, double x, double y, double r) => g.Children.Add(new GeometryDrawing(B(hex), null, new EllipseGeometry(new Point(x, y), r, r)));

    /// <summary>Sol com raios (gira no centro da imagem).</summary>
    public static DrawingImage Sun()
    {
        var g = new DrawingGroup();
        for (int i = 0; i < 8; i++)
            g.Children.Add(new GeometryDrawing(B("#FFC400"), null, new GeometryGroup { Children = { Geometry.Parse("M-16 -94 L0 -146 L16 -94 Z") }, Transform = new RotateTransform(i * 45) }));
        Dot(g, "#FFC400", 0, 0, 76);
        var img = new DrawingImage(g);
        img.Freeze();
        return img;
    }

    /// <summary>O PC de férias; com <paramref name="beach"/>, também a areia, o sol e a palmeira.</summary>
    public static DrawingImage Vacation(bool beach)
    {
        var g = new DrawingGroup();
        if (beach)
        {
            Dot(g, "#FFC400", 60, 176, 56);
            Fill(g, "#E9B65C", "M0 260 Q90 200 230 200 Q440 200 440 260 Z");
            Fill(g, "#4A2A0C", "M388 222 Q402 150 376 78 L386 76 Q416 150 404 222 Z");
            Fill(g, "#2A8A45", "M380 78 Q340 40 292 66 Q340 62 380 84 Z M380 78 Q352 14 304 14 Q352 34 376 84 Z M382 78 Q398 18 438 14 Q408 40 388 84 Z M382 78 Q424 56 440 92 Q412 74 382 86 Z M380 78 Q338 74 322 112 Q350 88 384 86 Z");
            Dot(g, "#5B3310", 376, 88, 7);
            Dot(g, "#6E4016", 388, 91, 7);
        }
        // guarda-sol
        Line(g, "#FFFFFF", 5, "M206 66 L226 226");
        var shade = new DrawingGroup { Transform = new RotateTransform(-7, 206, 66) };
        Fill(shade, "#FFFFFF", "M112 100 A94 74 0 0 1 300 100 Z");
        Fill(shade, "#E8472B", "M112 100 A94 74 0 0 1 206 26 Q160 50 150 100 Z M206 26 Q188 56 186 100 H226 Q224 56 206 26 Z M206 26 A94 74 0 0 1 300 100 H262 Q252 50 206 26 Z");
        g.Children.Add(shade);
        // espreguiçadeira
        Line(g, "#8A5426", 7, "M112 214 L268 214 M130 214 L122 236 M252 214 L260 236 M112 214 L82 156");
        Line(g, "#FFFFFF", 9, "M86 160 L114 210 H266");
        // o PC de óculos escuros
        Fill(g, "#26262B", "M134 200 H236 L250 209 H122 Z");
        g.Children.Add(new GeometryDrawing(B("#17171A"), null, new RectangleGeometry(new Rect(134, 132, 102, 70), 7, 7)));
        g.Children.Add(new GeometryDrawing(B("#FFC400"), null, new RectangleGeometry(new Rect(141, 139, 88, 56), 3, 3)));
        g.Children.Add(new GeometryDrawing(B("#111111"), P("#111111", 4), Geometry.Parse("M152 154 H218 M154 154 Q154 171 168 171 Q182 171 183 154 Z M187 154 Q188 171 202 171 Q216 171 216 154 Z")));
        Line(g, "#FFFFFF", 2.5, "M160 158 L166 166 M193 158 L199 166");
        Line(g, "#111111", 4, "M174 180 Q185 189 196 180");
        var img = new DrawingImage(g);
        img.Freeze();
        return img;
    }

    /// <summary>Ondas do rodapé da faixa (largura fixa; o resto é cortado pela borda). Andam um desenho por vez, em laço.</summary>
    public static Canvas Waves(out TranslateTransform move)
    {
        move = new TranslateTransform();
        var data = new System.Text.StringBuilder("M0 5");
        for (double x = 0; x < 3200; x += WaveStep / 2)
            data.Append(System.FormattableString.Invariant($" Q {x + 10} 0 {x + 20} 5 Q {x + 30} 10 {x + 40} 5"));
        string crest = data.ToString();
        var canvas = new Canvas { Height = 12, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = move };
        canvas.Children.Add(new Path { Data = Geometry.Parse(crest + " V14 H0 Z"), Fill = B("#0B5A6B") });
        canvas.Children.Add(new Path { Data = Geometry.Parse(crest), Stroke = B("#7FE0E6"), StrokeThickness = 1.5 });
        return canvas;
    }

    /// <summary>Liga ou desliga o movimento do sol e das ondas (poucos quadros por segundo, para não pesar).</summary>
    public static void Animate(RotateTransform sun, TranslateTransform waves, bool on)
    {
        if (!on)
        {
            sun.BeginAnimation(RotateTransform.AngleProperty, null);
            waves.BeginAnimation(TranslateTransform.XProperty, null);
            return;
        }
        var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(40)) { RepeatBehavior = RepeatBehavior.Forever };
        var slide = new DoubleAnimation(-WaveStep, 0, TimeSpan.FromSeconds(7)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(spin, 20);
        Timeline.SetDesiredFrameRate(slide, 20);
        sun.BeginAnimation(RotateTransform.AngleProperty, spin);
        waves.BeginAnimation(TranslateTransform.XProperty, slide);
    }
}
