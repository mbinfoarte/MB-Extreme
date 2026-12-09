using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MBExtreme.Core.Diagnostics;

namespace MBExtreme.UI.Controls;

/// <summary>Um item da roda: nome curto, linha de situação, cor, ícone e o nome completo (dica e leitor de tela).</summary>
internal sealed record WheelNode(string Title, string Status, WheelState State, string Glyph, string Tip);

/// <summary>
/// Roda da saúde do Painel (estilo "fluxo de luz"): o anel da nota no centro e os itens em volta, cada um ligado ao centro por um
/// feixe de fios finos com faíscas. O item em execução acende, um raio neon corre do centro até ele e o anel vira a barra de andamento.
/// Com as animações desligadas, tudo fica parado (o fio do item em execução só fica aceso).
/// </summary>
internal sealed class HealthWheelView : Grid
{
    private const double StrandStart = 122, NodeRadius = 34, LabelGap = 46, LabelWidth = 150, Travel = 0.65;
    private static readonly Color Yellow = Color.FromRgb(0xFF, 0xC4, 0x00);
    private static readonly Color Red = Color.FromRgb(0xFF, 0x5A, 0x5F);
    private static readonly Color Green = Color.FromRgb(0x34, 0xD1, 0x7A);
    private static readonly Color Gray = Color.FromRgb(0x7A, 0x7A, 0x82);
    private static readonly Color Spark = Color.FromRgb(0xFF, 0xF6, 0xC8);

    private readonly StaticLayer _static;
    private readonly AnimLayer _anim;
    private readonly Canvas _hits = new();
    private IReadOnlyList<WheelNode> _nodes = Array.Empty<WheelNode>();
    private IReadOnlyList<WheelSpot> _spots = Array.Empty<WheelSpot>();
    private List<Point[]>[] _strands = Array.Empty<List<Point[]>>();
    private int _active = -1, _selected = -1;
    private DateTime _activeSince = DateTime.Now;

    /// <summary>O anel da nota (e da barra de andamento) no centro.</summary>
    public ScoreCore Core { get; } = new(250);
    /// <summary>Número grande no centro: a nota ou a porcentagem.</summary>
    public TextBlock Number { get; } = new() { FontSize = 50, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    /// <summary>Linha embaixo do número ("saúde do PC", "verificando", "corrigindo").</summary>
    public TextBlock Caption { get; } = new() { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
    /// <summary>Lugar do botão no centro (Analisar).</summary>
    public ContentControl CenterButton { get; } = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };

    /// <summary>Botões pequenos de cada item (Corrigir, Resolver, Ignorar...), mostrados embaixo do nome. Null: nenhum.</summary>
    public Func<int, FrameworkElement?>? ActionsFor { get; set; }

    /// <summary>Clicou num item da roda.</summary>
    public event Action<int>? NodeClicked;

    public HealthWheelView()
    {
        Height = 600;
        ClipToBounds = true;
        _static = new StaticLayer(this);
        _anim = new AnimLayer(this);
        Children.Add(_static);
        Children.Add(_anim);
        Core.Margin = new Thickness(0, 0, 0, 20);   // o centro fica 10 px acima do meio (HealthWheel.Center)
        Children.Add(Core);
        var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 20) };
        Caption.Foreground = (Brush)Application.Current.FindResource("MutedBrush");
        Number.Foreground = new SolidColorBrush(Yellow);
        center.Children.Add(Number);
        center.Children.Add(Caption);
        center.Children.Add(CenterButton);
        Children.Add(center);
        Children.Add(_hits);
        SizeChanged += (_, _) => Rebuild();
    }

    /// <summary>Remonta os botões de ação (depois de ignorar, corrigir ou analisar).</summary>
    public void RefreshActions() => BuildHits();

    public void SetNodes(IReadOnlyList<WheelNode> nodes)
    {
        _nodes = nodes;
        Rebuild();
    }

    /// <summary>Item em execução (-1: nenhum). Mudar reinicia o raio do centro até ele.</summary>
    public int Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            _activeSince = DateTime.Now;
            _static.Refresh();
            _anim.InvalidateVisual();
        }
    }

    /// <summary>Item escolhido para ver no detalhe (fica com o nome em amarelo).</summary>
    public int Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; _static.Refresh(); }
    }

    private void Rebuild()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1 || h < 1) return;
        _spots = HealthWheel.Place(_nodes.Count, w, h);
        var (cx, cy) = HealthWheel.Center(w, h);
        _strands = new List<Point[]>[_nodes.Count];
        for (int i = 0; i < _nodes.Count; i++)
        {
            var s = _spots[i];
            var list = new List<Point[]>();
            int[] offsets = s.Vertical ? new[] { -1, 0, 1 } : new[] { -3, -2, -1, 0, 1, 2, 3 };
            foreach (int o in offsets) list.Add(Strand(cx, cy, s, o));
            _strands[i] = list;
        }
        BuildHits();
        _static.Refresh();
        _anim.InvalidateVisual();
    }

    /// <summary>Um fio do centro até o item, em pontos (o raio e as faíscas andam por eles).</summary>
    private static Point[] Strand(double cx, double cy, WheelSpot s, int o)
    {
        const int steps = 40;
        var pts = new Point[steps + 1];
        if (s.Vertical)
        {
            int dy = s.Y < cy ? -1 : 1;
            var a = new Point(cx + o * 2, cy + dy * StrandStart);
            var b = new Point(cx + o * 2, s.Y - dy * (NodeRadius + 8));
            for (int k = 0; k <= steps; k++) pts[k] = a + (b - a) * ((double)k / steps);
            return pts;
        }
        int d = s.X > cx ? 1 : -1;
        var p0 = new Point(cx + d * StrandStart, cy + o * 3);
        var p1 = new Point(p0.X + d * 150, p0.Y + o * 7);
        var p2 = new Point(s.X - d * 170, s.Y + o * 4);
        var p3 = new Point(s.X - d * (NodeRadius + 10), s.Y);
        for (int k = 0; k <= steps; k++)
        {
            double t = (double)k / steps, u = 1 - t;
            pts[k] = new Point(u * u * u * p0.X + 3 * u * u * t * p1.X + 3 * u * t * t * p2.X + t * t * t * p3.X,
                               u * u * u * p0.Y + 3 * u * u * t * p1.Y + 3 * u * t * t * p2.Y + t * t * t * p3.Y);
        }
        return pts;
    }

    private static int Main(List<Point[]> strands) => strands.Count / 2;

    /// <summary>Botões invisíveis em cima de cada item: clique, teclado e leitor de tela.</summary>
    private void BuildHits()
    {
        _hits.Children.Clear();
        if (_spots.Count != _nodes.Count) return;   // ainda sem tamanho: monta quando a roda for medida
        for (int i = 0; i < _nodes.Count; i++)
        {
            var s = _spots[i];
            double width = NodeRadius + LabelGap + LabelWidth;
            var b = new Button { Width = width, Height = NodeRadius * 2 + 4, Cursor = Cursors.Hand, ToolTip = _nodes[i].Tip, Template = HitTemplate() };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{_nodes[i].Tip}: {_nodes[i].Status}");
            Canvas.SetLeft(b, s.LabelSide > 0 ? s.X - NodeRadius : s.X - LabelGap - LabelWidth);
            Canvas.SetTop(b, s.Y - NodeRadius - 2);
            int index = i;
            b.Click += (_, _) => NodeClicked?.Invoke(index);
            _hits.Children.Add(b);
        }
        // as ações ficam por cima dos botões invisíveis, logo embaixo da linha de situação
        for (int i = 0; i < _nodes.Count; i++)
        {
            if (ActionsFor?.Invoke(i) is not { } actions) continue;
            var s = _spots[i];
            var host = new Grid { Width = LabelWidth + 40 };
            actions.HorizontalAlignment = s.LabelSide > 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            if (s.LabelSide < 0) actions.Margin = new Thickness(0, 0, -6, 0);   // o último botão encosta na borda do nome (tira o espaço que sobra depois dele)
            host.Children.Add(actions);
            Canvas.SetLeft(host, s.LabelSide > 0 ? s.X + LabelGap : s.X - LabelGap - LabelWidth - 40);
            Canvas.SetTop(host, s.Y + 20);
            _hits.Children.Add(host);
        }
    }

    private static ControlTemplate HitTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        t.VisualTree = border;
        return t;
    }

    private Color StateColor(int i) => i == _active ? Yellow : _nodes[i].State switch
    {
        WheelState.Bad => Red,
        WheelState.Pending or WheelState.Unverified => Gray,
        _ => Yellow,
    };

    private Color StatusColor(int i) => i == _active ? Colors.White : _nodes[i].State switch
    {
        WheelState.Ok => Green,
        WheelState.Attention => Yellow,
        WheelState.Bad => Red,
        _ => Color.FromRgb(0x8E, 0x8E, 0x96),
    };

    private static Color A(Color c, double alpha) => Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), c.R, c.G, c.B);

    private static StreamGeometry Line(Point[] pts, int from = 0, int to = -1)
    {
        if (to < 0) to = pts.Length - 1;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(pts[from], false, false);
            for (int k = from + 1; k <= to; k++) ctx.LineTo(pts[k], true, false);
        }
        g.Freeze();
        return g;
    }

    private static FormattedText Text(string text, double size, Color color, FontWeight weight, double maxWidth, TextAlignment align, Visual v, string font = "Segoe UI")
    {
        var typeface = new Typeface(new FontFamily(font), FontStyles.Normal, weight, FontStretches.Normal);
        double dip = VisualTreeHelper.GetDpi(v).PixelsPerDip;
        FormattedText Make(string t) => new(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, new SolidColorBrush(color), dip) { TextAlignment = align };
        var ft = Make(text);
        if (maxWidth <= 0 || ft.WidthIncludingTrailingWhitespace <= maxWidth) return ft;
        // não cabe: corta no fim e põe "..." (sem quebrar a linha entre palavras, que escondia o resto sem aviso)
        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (Make(text[..mid].TrimEnd() + "...").WidthIncludingTrailingWhitespace <= maxWidth) lo = mid; else hi = mid - 1;
        }
        return Make(text[..lo].TrimEnd() + "...");
    }

    /// <summary>Parte parada: onda de pontos, fios, setas, círculos, ícones e nomes. Só redesenha quando algo muda.</summary>
    private sealed class StaticLayer(HealthWheelView owner) : FrameworkElement
    {
        // desenhada uma vez numa imagem (na resolução da tela): a cada quadro das faíscas, o Windows só copia a imagem
        private RenderTargetBitmap? _cache;

        public void Refresh()
        {
            _cache = null;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 1 || h < 1) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            if (_cache is null || Math.Abs(_cache.Width - w) > 0.5 || Math.Abs(_cache.Height - h) > 0.5)
            {
                var visual = new DrawingVisual();
                using (var c = visual.RenderOpen()) Draw(c, w, h);
                var bmp = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(w * dpi.DpiScaleX)), Math.Max(1, (int)Math.Ceiling(h * dpi.DpiScaleY)),
                    dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                bmp.Render(visual);
                bmp.Freeze();
                _cache = bmp;
            }
            dc.DrawImage(_cache, new Rect(0, 0, w, h));
        }

        private void Draw(DrawingContext dc, double w, double h)
        {
            var o = owner;
            if (o._strands.Length != o._nodes.Count) return;

            // onda de pontos no rodapé
            for (int r = 0; r < 7; r++)
                for (double x = -10; x < w + 10; x += 9)
                {
                    double y = h - 14 - r * 8 + Math.Sin(x / 85 + r * 0.7) * 12 * (1 - r * 0.1);
                    double alpha = (0.05 + r * 0.035) * (0.4 + 0.6 * Math.Sin(Math.PI * Math.Clamp(x / w, 0, 1)));
                    dc.DrawEllipse(new SolidColorBrush(A(Yellow, alpha)), null, new Point(x, y), 1, 1);
                }

            for (int i = 0; i < o._nodes.Count; i++)
            {
                bool on = i == o._active, sel = i == o._selected;
                var color = o.StateColor(i);
                var strands = o._strands[i];
                int main = Main(strands);
                for (int k = 0; k < strands.Count; k++)
                {
                    bool isMain = k == main;
                    double alpha = on ? (isMain ? 0.95 : 0.5) : isMain ? 0.55 : 0.16;
                    var pen = new Pen(new SolidColorBrush(A(color, alpha)), isMain ? 1.5 : 0.9);
                    if (isMain && o._spots[i].Vertical) pen.DashStyle = new DashStyle(new double[] { 2, 4 }, 0);
                    dc.DrawGeometry(null, pen, Line(strands[k]));
                }
                // seta na ponta do fio principal
                var path = strands[main];
                var tip = path[^1];
                var dir = tip - path[^3];
                dir.Normalize();
                var back = tip - dir * 7;
                var normal = new Vector(-dir.Y, dir.X) * 4;
                var arrow = new Pen(new SolidColorBrush(A(color, 0.9)), 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(arrow, back + normal, tip);
                dc.DrawLine(arrow, back - normal, tip);

                var s = o._spots[i];
                var c = new Point(s.X, s.Y);
                var state = o._nodes[i].State;
                if (on || sel || state is WheelState.Bad or WheelState.Attention)
                    dc.DrawEllipse(new RadialGradientBrush(A(color, on ? 0.45 : 0.28), A(color, 0)), null, c, NodeRadius * 1.6, NodeRadius * 1.6);
                var ring = on ? Colors.White : color;
                dc.DrawEllipse(new SolidColorBrush(on ? Color.FromRgb(0x3A, 0x2E, 0x05) : Color.FromRgb(0x0D, 0x0B, 0x04)),
                    new Pen(new SolidColorBrush(ring), on || sel ? 2.6 : 1.4), c, NodeRadius, NodeRadius);
                var glyph = Text(o._nodes[i].Glyph, 20, on ? Colors.White : color, FontWeights.Normal, 0, TextAlignment.Left, this, "Segoe MDL2 Assets");
                dc.DrawText(glyph, new Point(s.X - glyph.Width / 2, s.Y - glyph.Height / 2));

                // monta sempre alinhado à esquerda (o corte com "..." fica no fim) e, do lado esquerdo da roda, encosta o texto à direita
                double left = s.LabelSide > 0 ? s.X + LabelGap : s.X - LabelGap - LabelWidth;
                // o texto usa só o espaço que aparece: perto da borda do quadro, a largura diminui e o "..." entra antes do corte
                double room = Math.Max(40, s.LabelSide > 0 ? Math.Min(LabelWidth, w - left - 4) : Math.Min(LabelWidth, s.X - LabelGap - 4));
                double X(FormattedText t) => s.LabelSide > 0 ? left : left + LabelWidth - Math.Min(t.Width, room);
                var name = Text(o._nodes[i].Title, 13, on || sel ? Yellow : Color.FromRgb(0xE6, 0xE6, 0xE6), on || sel ? FontWeights.Bold : FontWeights.Normal, room, TextAlignment.Left, this);
                dc.DrawText(name, new Point(X(name), s.Y - 19));
                var status = Text(o._nodes[i].Status, 12, o.StatusColor(i), FontWeights.Normal, room, TextAlignment.Left, this);
                dc.DrawText(status, new Point(X(status), s.Y + 1));
            }
        }
    }

    /// <summary>Parte que se mexe a cada quadro: faíscas nos fios, o raio até o item em execução e o halo pulsando nele.</summary>
    private sealed class AnimLayer : FrameworkElement
    {
        private readonly HealthWheelView _o;
        private readonly DateTime _start = DateTime.Now;
        private bool _hooked;

        public AnimLayer(HealthWheelView owner)
        {
            _o = owner;
            IsHitTestVisible = false;
            Loaded += (_, _) => Hook(true);
            Unloaded += (_, _) => Hook(false);
            IsVisibleChanged += (_, _) => Hook(IsVisible);
        }

        private void Hook(bool on)
        {
            bool animate = on && Motion.Enabled;
            if (animate == _hooked) return;
            _hooked = animate;
            if (animate) AnimClock.Add(Tick);
            else AnimClock.Remove(Tick);
            InvalidateVisual();
        }

        private void Tick()
        {
            if (AnimClock.Shown(this)) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var o = _o;
            if (o._strands.Length != o._nodes.Count) return;
            double t = (DateTime.Now - _start).TotalSeconds;

            // faíscas correndo do centro para fora em alguns fios de cada item
            if (_hooked)
                for (int i = 0; i < o._strands.Length; i++)
                {
                    var strands = o._strands[i];
                    for (int k = 0; k < strands.Count; k += 2)
                    {
                        double phase = (t * 0.42 + i * 0.37 + k * 0.23) % 1;
                        var p = At(strands[k], phase);
                        double alpha = 0.75 * Math.Sin(Math.PI * phase);
                        dc.DrawEllipse(new SolidColorBrush(A(Spark, alpha)), null, p, 1.6, 1.6);
                        dc.DrawEllipse(new SolidColorBrush(A(Spark, alpha * 0.4)), null, At(strands[k], Math.Max(0, phase - 0.03)), 1.1, 1.1);
                    }
                }

            int a = o._active;
            if (a < 0 || a >= o._strands.Length) return;
            var main = o._strands[a][Main(o._strands[a])];
            double el = (DateTime.Now - o._activeSince).TotalSeconds;
            double f = _hooked ? Math.Min(1, el / Travel) : 1;
            if (f < 1)
            {
                // raio neon correndo do centro até o item
                int head = (int)Math.Round(f * (main.Length - 1));
                int tail = Math.Max(0, head - 8);
                if (head > tail)
                {
                    var g = Line(main, tail, head);
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(A(Yellow, 0.35)), 9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(A(Color.FromRgb(0xFF, 0xE0, 0x70), 0.8)), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xE6)), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
                }
                dc.DrawEllipse(new RadialGradientBrush(A(Color.FromRgb(0xFF, 0xF0, 0xA0), 0.9), A(Yellow, 0)), null, main[head], 11, 11);
                return;
            }
            // chegou: o fio fica aceso, pulsando, e o halo pulsa em volta do item
            double pulse = _hooked ? 0.55 + 0.45 * Math.Sin(el * 11) : 1;
            var whole = Line(main);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(A(Yellow, 0.3 * pulse)), 7), whole);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(A(Color.FromRgb(0xFF, 0xFB, 0xE6), pulse)), 2), whole);
            if (_hooked)
            {
                double ph = el % 1;
                var s = o._spots[a];
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(A(Yellow, 0.9 * (1 - ph))), 3), new Point(s.X, s.Y), NodeRadius * (1 + 0.7 * ph), NodeRadius * (1 + 0.7 * ph));
            }
        }

        private static Point At(Point[] pts, double f)
        {
            double x = f * (pts.Length - 1);
            int i = Math.Min(pts.Length - 2, (int)x);
            return pts[i] + (pts[i + 1] - pts[i]) * (x - i);
        }
    }
}
