#nullable disable
using System;
using System.Collections.Generic;

namespace MBExtreme.Core.Setup
{
    public enum PcShapeKind { Rect, Circle, Poly, Glow, Text }

    /// <summary>Uma forma pronta para desenhar. Cores em 0xAARRGGBB; 0 = sem preenchimento ou sem contorno.</summary>
    public sealed class PcShape
    {
        public PcShapeKind Kind;
        /// <summary>Canto de cima à esquerda (Rect) ou centro (Circle, Glow e Text).</summary>
        public double X, Y;
        public double Width, Height;
        /// <summary>Raio do círculo, do brilho ou dos cantos; no texto, a altura da letra.</summary>
        public double Radius;
        /// <summary>x, y, x, y… (Poly).</summary>
        public double[] Points;
        public bool Closed;
        public uint Fill, Stroke;
        public double Thickness;
        public bool Dashed;
        public string Text;
    }

    /// <summary>
    /// O desenho do instalador: um gabinete vazio que ganha as peças conforme a instalação anda e, no fim, liga.
    /// Só faz as contas e devolve as formas. Quem desenha é a tela: WPF no instalador completo, GDI+ no pequeno
    /// (que compila este mesmo arquivo em .NET Framework 4.8, por isso a escrita simples).
    /// </summary>
    public static class PcBuildScene
    {
        public const double Width = 340, Height = 400;

        /// <summary>As peças, na ordem em que entram, e em que porcentagem cada uma já está no lugar.</summary>
        public static readonly string[] Parts = { "Placa-mãe", "Processador", "Memória", "Placa de vídeo", "Fonte", "Ventoinhas" };
        private static readonly double[] Starts = { 1, 16, 31, 48, 64, 78 };
        private const double Travel = 9;

        public static bool IsMounted(int part, double percent)
        {
            return percent >= Starts[part] + (part == 5 ? 21 : part == 2 ? 14 : Travel);
        }

        private const uint Yellow = 0xFFFFC400, Gray = 0xFF4B4B53, Line = 0xFF5A5A63, Dim = 0xFF45434A;

        /// <param name="percent">0 a 100: até onde a montagem já foi.</param>
        /// <param name="power">0 a 1: 0 = desligado, 1 = o PC ligou e tudo está aceso.</param>
        /// <param name="seconds">Relógio da animação (as ventoinhas giram com ele).</param>
        public static List<PcShape> Build(double percent, double power, double seconds)
        {
            var s = new List<PcShape>();
            Backdrop(s, percent, power);
            Case(s, power);

            // placa-mãe, da esquerda
            Enter(s, percent, Starts[0], -60, 0, Board, seconds, 0);
            // processador com o cooler, de cima; gira depois que encaixa
            Enter(s, percent, Starts[1], 0, -90, Cooler, seconds, Math.Max(power, Ramp(percent, 27, 8)));
            // quatro pentes de memória, um depois do outro
            for (int i = 0; i < 4; i++)
            {
                double x = 172 + i * 12;
                Enter(s, percent, Starts[2] + i * 1.6, 0, -70, (o, dx, dy, a, t, p, ghost) => Stick(o, x + dx, 70 + dy, a, t + x, p, ghost), seconds, power);
            }
            Enter(s, percent, Starts[3], -130, 0, Graphics, seconds, Math.Max(power, Ramp(percent, 59, 8)));
            Enter(s, percent, Starts[4], 0, 90, Supply, seconds, power);
            for (int i = 0; i < 3; i++)
            {
                double y = 96 + i * 94;
                Enter(s, percent, Starts[5] + i * 6, 90, 0, (o, dx, dy, a, t, p, ghost) =>
                {
                    if (ghost) Ring(o, 272, y, 29, a);
                    else Fan(o, 272 + dx, y + dy, 29, a, t, p);
                }, seconds, Math.Max(power, Ramp(percent, Starts[5] + i * 6 + Travel, 4)));
            }
            Glass(s);
            return s;
        }

        /// <summary>Enquanto baixa: o gabinete vazio e o lugar de cada peça acende quando ela chega.</summary>
        public static List<PcShape> BuildDownload(double percent)
        {
            var s = new List<PcShape>();
            Backdrop(s, percent * .5, 0);
            Case(s, 0);
            Piece[] pieces =
            {
                Board, Cooler,
                (o, dx, dy, a, t, p, ghost) => { for (int i = 0; i < 4; i++) Stick(o, 172 + i * 12, 70, a, t, p, true); },
                Graphics, Supply,
                (o, dx, dy, a, t, p, ghost) => { for (int i = 0; i < 3; i++) Ring(o, 272, 96 + i * 94, 29, a); },
            };
            for (int i = 0; i < pieces.Length; i++)
            {
                double arrived = Ramp(percent, i * 16, 16);
                int first = s.Count;
                pieces[i](s, 0, 0, 1, 0, 0, true);
                for (int k = first; k < s.Count; k++)
                {
                    s[k].Stroke = Mix(Dim, Yellow, arrived);
                    s[k].Dashed = arrived < 1;
                }
            }
            Glass(s);
            return s;
        }

        private delegate void Piece(List<PcShape> to, double dx, double dy, double alpha, double seconds, double power, bool ghost);

        /// <summary>A peça vem de fora, encaixa e dá um brilho; antes disso, só o contorno tracejado do lugar dela.</summary>
        private static void Enter(List<PcShape> s, double percent, double start, double fromX, double fromY, Piece piece, double seconds, double power)
        {
            double v = Ease(Ramp(percent, start, Travel));
            if (v < 1) piece(s, 0, 0, 1 - v, seconds, power, true);
            if (v <= 0) return;
            piece(s, fromX * (1 - v), fromY * (1 - v), Clamp(v * 1.3), seconds, power, false);
            if (v < .7 || v >= 1) return;
            int first = s.Count;
            piece(s, 0, 0, 1, seconds, power, true);
            for (int i = first; i < s.Count; i++)
            {
                s[i].Stroke = Fade(Yellow, (1 - v) * 2);
                s[i].Thickness = 5;
                s[i].Dashed = false;
            }
        }

        private static void Backdrop(List<PcShape> s, double percent, double power)
        {
            s.Add(new PcShape { Kind = PcShapeKind.Glow, X = 170, Y = 190, Radius = 200, Fill = Fade(Yellow, .07 + percent / 700 + power * .12) });
        }

        private static void Case(List<PcShape> s, double power)
        {
            if (power > 0)
            {
                Rect(s, 28, 20, 284, 344, 16, 0, Fade(Yellow, .08 * power), 16);
                Rect(s, 28, 20, 284, 344, 16, 0, Fade(Yellow, .16 * power), 9);
            }
            Rect(s, 54, 364, 46, 10, 0, Gray, 0, 0);
            Rect(s, 240, 364, 46, 10, 0, Gray, 0, 0);
            Rect(s, 28, 20, 284, 344, 16, 0xFF111114, Mix(Gray, Yellow, power), 3);
        }

        private static void Glass(List<PcShape> s)
        {
            Poly(s, true, 0x0CFFFFFF, 0, 0, 40, 32, 100, 32, 46, 182, 40, 182);
        }

        private static void Board(List<PcShape> s, double dx, double dy, double a, double t, double p, bool ghost)
        {
            if (ghost) { Ghost(s, 46, 38, 178, 214, 6, a); return; }
            Rect(s, 46 + dx, 38 + dy, 178, 214, 6, Fade(0xFF1B1D1A, a), Fade(0xFF565B45, a), 1);
            uint trace = Fade(0xFF8A7A2A, a);
            Poly(s, false, 0, trace, 1.5, 58 + dx, 64 + dy, 88 + dx, 64 + dy, 88 + dx, 86 + dy);
            Poly(s, false, 0, trace, 1.5, 58 + dx, 162 + dy, 80 + dx, 162 + dy, 80 + dx, 172 + dy);
            Poly(s, false, 0, trace, 1.5, 198 + dx, 160 + dy, 168 + dx, 160 + dy);
            Poly(s, false, 0, trace, 1.5, 64 + dx, 240 + dy, 134 + dx, 240 + dy);
            Rect(s, 56 + dx, 96 + dy, 12, 44, 1, Fade(0xFF34363A, a), 0, 0);
            Rect(s, 78 + dx, 48 + dy, 80, 12, 1, Fade(0xFF34363A, a), 0, 0);
        }

        private static void Cooler(List<PcShape> s, double dx, double dy, double a, double t, double p, bool ghost)
        {
            if (ghost) Ring(s, 120, 108, 36, a);
            else Fan(s, 120 + dx, 108 + dy, 36, a, t, p);
        }

        private static void Stick(List<PcShape> s, double x, double y, double a, double t, double p, bool ghost)
        {
            if (ghost) { Ghost(s, x, y, 8, 84, 2, a); return; }
            Rect(s, x, y, 8, 84, 2, Fade(0xFF3A3A42, a), 0, 0);
            // ligado: a luz corre pelos pentes, sem apagar de todo
            double glow = p > 0 ? .78 + .22 * Math.Sin(t * 3) * p : .9;
            Rect(s, x, y, 8, 22 + 62 * p, 2, Fade(Yellow, a * glow), 0, 0);
        }

        private static void Graphics(List<PcShape> s, double dx, double dy, double a, double t, double p, bool ghost)
        {
            if (ghost) { Ghost(s, 54, 178, 180, 54, 8, a); return; }
            double x = 54 + dx, y = 178 + dy;
            Rect(s, x, y, 180, 54, 8, Fade(0xFF26262C, a), Fade(Line, a), 1);
            Fan(s, x + 36, y + 27, 20, a, t, p);
            Fan(s, x + 86, y + 27, 20, a, t, p);
            Rect(s, x + 114, y + 20, 56, 14, 3, Fade(Yellow, a), 0, 0);
            s.Add(new PcShape { Kind = PcShapeKind.Text, Text = "MB", X = x + 142, Y = y + 27, Radius = 11, Fill = Fade(0xFF0B0B0B, a) });
        }

        private static void Supply(List<PcShape> s, double dx, double dy, double a, double t, double p, bool ghost)
        {
            if (ghost) { Ghost(s, 44, 274, 180, 74, 6, a); return; }
            double x = 44 + dx, y = 274 + dy;
            Rect(s, x, y, 180, 74, 6, Fade(0xFF202026, a), Fade(Line, a), 1);
            for (int i = 0; i < 5; i++) Rect(s, x + 14, y + 13 + i * 10, 62, 3, 1, Fade(0xFF3C3C44, a), 0, 0);
            Poly(s, true, Fade(Yellow, a), 0, 0, x + 130, y + 16, x + 116, y + 40, x + 128, y + 40, x + 123, y + 60, x + 142, y + 33, x + 129, y + 33);
        }

        private static void Fan(List<PcShape> s, double x, double y, double r, double a, double t, double p)
        {
            uint rim = Mix(Gray, Yellow, p);
            if (p > 0)
            {
                Circle(s, x, y, r, 0, Fade(Yellow, .10 * p * a), 12);
                Circle(s, x, y, r, 0, Fade(Yellow, .16 * p * a), 7);
            }
            Circle(s, x, y, r, Fade(0xFF0F0F12, a), Fade(rim, a), 2.5);
            uint blade = Fade(Mix(0xFF2A2A2F, 0xFF6D5A14, p), a);
            double turn = p > 0 ? t * 5 % (2 * Math.PI) : 0;
            for (int i = 0; i < 7; i++)
            {
                double c = Math.Cos(turn + i * 2 * Math.PI / 7), n = Math.Sin(turn + i * 2 * Math.PI / 7);
                var points = new List<double>();
                // pá: duas curvas do centro até a ponta e de volta
                Curve(points, x, y, c, n, 0, 0, r * .5, -r * .5, r * .86, -r * .12);
                Curve(points, x, y, c, n, r * .86, -r * .12, r * .45, -r * .05, 0, 0);
                s.Add(new PcShape { Kind = PcShapeKind.Poly, Closed = true, Points = points.ToArray(), Fill = blade });
            }
            Circle(s, x, y, r * .2, Fade(rim, a), 0, 0);
        }

        private static void Curve(List<double> to, double x, double y, double cos, double sin, double x0, double y0, double x1, double y1, double x2, double y2)
        {
            for (int i = 0; i <= 6; i++)
            {
                double u = i / 6.0, w = 1 - u;
                double px = w * w * x0 + 2 * w * u * x1 + u * u * x2, py = w * w * y0 + 2 * w * u * y1 + u * u * y2;
                to.Add(x + px * cos - py * sin);
                to.Add(y + px * sin + py * cos);
            }
        }

        private static void Ghost(List<PcShape> s, double x, double y, double w, double h, double r, double a)
        {
            Rect(s, x, y, w, h, r, 0, Fade(Dim, a), 1.5);
            s[s.Count - 1].Dashed = true;
        }

        private static void Ring(List<PcShape> s, double x, double y, double r, double a)
        {
            Circle(s, x, y, r, 0, Fade(Dim, a), 1.5);
            s[s.Count - 1].Dashed = true;
        }

        private static void Rect(List<PcShape> s, double x, double y, double w, double h, double r, uint fill, uint stroke, double thick)
        {
            s.Add(new PcShape { Kind = PcShapeKind.Rect, X = x, Y = y, Width = w, Height = h, Radius = r, Fill = fill, Stroke = stroke, Thickness = thick });
        }

        private static void Circle(List<PcShape> s, double x, double y, double r, uint fill, uint stroke, double thick)
        {
            s.Add(new PcShape { Kind = PcShapeKind.Circle, X = x, Y = y, Radius = r, Fill = fill, Stroke = stroke, Thickness = thick });
        }

        private static void Poly(List<PcShape> s, bool closed, uint fill, uint stroke, double thick, params double[] points)
        {
            s.Add(new PcShape { Kind = PcShapeKind.Poly, Closed = closed, Points = points, Fill = fill, Stroke = stroke, Thickness = thick });
        }

        private static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }
        private static double Ramp(double value, double start, double length) { return Clamp((value - start) / length); }
        private static double Ease(double t) { return 1 - Math.Pow(1 - t, 3); }

        private static uint Fade(uint color, double alpha)
        {
            return (color & 0x00FFFFFF) | ((uint)Math.Round((color >> 24) * Clamp(alpha)) << 24);
        }

        private static uint Mix(uint from, uint to, double amount)
        {
            uint result = 0;
            for (int shift = 0; shift < 32; shift += 8)
            {
                double a = (from >> shift) & 255, b = (to >> shift) & 255;
                result |= (uint)Math.Round(a + (b - a) * Clamp(amount)) << shift;
            }
            return result;
        }
    }

    /// <summary>
    /// Faz a porcentagem da tela andar de forma suave atrás da real. Nunca passa da real:
    /// a cópia pode terminar em um segundo e a pessoa ainda vê o PC sendo montado.
    /// </summary>
    public sealed class SmoothProgress
    {
        private readonly Queue<KeyValuePair<double, string>> _messages = new Queue<KeyValuePair<double, string>>();

        /// <summary>Pontos por segundo, no máximo.</summary>
        public double Speed = 40;
        public double Target { get; private set; }
        public double Shown { get; private set; }
        public string Message { get; private set; } = "";

        public void Report(double percent, string message)
        {
            Target = Math.Max(Target, Math.Min(100, percent));
            _messages.Enqueue(new KeyValuePair<double, string>(percent, message));
        }

        /// <summary>Avança o tempo. O texto só muda quando a porcentagem da tela chega na etapa dele.</summary>
        public void Step(double seconds)
        {
            Shown = Math.Min(Target, Shown + Speed * Math.Max(0, seconds));
            Settle();
        }

        /// <summary>Vai direto para o valor real (animações do Windows desligadas).</summary>
        public void Jump()
        {
            Shown = Target;
            Settle();
        }

        private void Settle()
        {
            while (_messages.Count > 0 && _messages.Peek().Key <= Shown + .001) Message = _messages.Dequeue().Value;
        }
    }
}
