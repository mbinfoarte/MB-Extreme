using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using MBExtreme.Core.Setup;

namespace MBExtreme.Bootstrap
{
    internal static class Program
    {
        public const string Repository = "mbinfoarte/MB-Extreme-Download";

        /// <summary>Reserva: enquanto as versões ainda saem no repositório principal.</summary>
        public const string FallbackRepository = "mbinfoarte/MB-Extreme";
        public const string ReleasesPage = "https://github.com/" + Repository + "/releases";

        [STAThread]
        private static void Main(string[] args)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 2 && args[0] == "--fotos") { BootstrapForm.SavePhotos(args[1]); return; }
            Application.Run(new BootstrapForm());
        }
    }

    /// <summary>Janela do instalador online: procura, baixa, confere e abre o instalador completo.</summary>
    internal sealed class BootstrapForm : Form
    {
        private static readonly Color Back = Color.FromArgb(11, 11, 12);
        private static readonly Color Surface = Color.FromArgb(42, 39, 24);
        private static readonly Color Accent = Color.FromArgb(255, 196, 0);
        private static readonly Color Muted = Color.FromArgb(160, 160, 168);

        private readonly PcControl _pc = new PcControl();
        private readonly PictureBox _logo = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        private readonly Label _title = new Label();
        private readonly Label _percent = new Label();
        private readonly Label _status = new Label();
        private readonly Label _detail = new Label();
        private readonly Panel _bar = new Panel();
        private readonly Button _action = new Button();
        private readonly Button _site = new Button();
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private double _progress;
        private bool _working;

        public BootstrapForm()
        {
            Text = "Instalar o MB Extreme";
            FormBorderStyle = FormBorderStyle.None;   // sem a janela quadrada: cantos arredondados
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(720, 440);
            BackColor = Back;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }

            using (var stream = typeof(BootstrapForm).Assembly.GetManifestResourceStream("logo.png"))
                if (stream != null) _logo.Image = Image.FromStream(new MemoryStream(ReadAll(stream)));
            _pc.SetBounds(18, 20, 340, 400);
            _logo.SetBounds(388, 52, 54, 54);
            _title.SetBounds(384, 118, 310, 44);
            _title.TextAlign = ContentAlignment.MiddleLeft;
            _title.Font = new Font("Segoe UI", 18f, FontStyle.Bold);
            _title.ForeColor = Color.White;

            _percent.SetBounds(382, 160, 310, 66);
            _percent.TextAlign = ContentAlignment.MiddleLeft;
            _percent.ForeColor = Accent;
            _percent.Font = new Font("Segoe UI", 40f, FontStyle.Bold);
            _status.SetBounds(385, 230, 305, 26);
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Font = new Font("Segoe UI Semibold", 11f);
            _bar.SetBounds(388, 262, 300, 7);
            _bar.BackColor = Surface;
            _bar.Paint += PaintBar;
            _detail.SetBounds(385, 278, 305, 62);
            _detail.ForeColor = Muted;
            _detail.Font = new Font("Segoe UI", 9.5f);

            StyleButton(_action, primary: true);
            _action.SetBounds(388, 352, 145, 40);
            _action.Click += (s, e) => { if (_working) _cts.Cancel(); else if (_cts.IsCancellationRequested) Close(); else Start(); };
            StyleButton(_site, primary: false);
            _site.SetBounds(543, 352, 145, 40);
            _site.Text = "Baixar pelo site";
            _site.Visible = false;
            _site.Click += (s, e) => OpenUrl(Program.ReleasesPage);

            // o X fica sempre: a janela não tem mais a barra do Windows
            var close = new Button { Text = "✕", Bounds = new Rectangle(676, 10, 34, 34), AccessibleName = "Fechar" };
            StyleButton(close, primary: false);
            close.FlatAppearance.BorderSize = 0;
            close.ForeColor = Muted;
            close.Click += (s, e) => Close();

            Controls.AddRange(new Control[] { close, _pc, _logo, _title, _status, _percent, _bar, _detail, _site, _action });
            foreach (Control part in new Control[] { this, _pc, _logo, _title, _status, _detail }) part.MouseDown += Drag;
            Load += (s, e) => Round();
            Resize += (s, e) => Round();
            Shown += (s, e) => { if (!_photo) Start(); };
            FormClosing += (s, e) => _cts.Cancel();
        }

        private void Round()
        {
            if (ClientSize.Width < 1) return;
            int d = 44 * ClientSize.Width / 720;   // acompanha a escala da tela
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, d, d, 180, 90);
                path.AddArc(Width - d, 0, d, d, 270, 90);
                path.AddArc(Width - d, Height - d, d, d, 0, 90);
                path.AddArc(0, Height - d, d, d, 90, 90);
                path.CloseFigure();
                Region = new Region(path);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        /// <summary>Arrasta a janela por qualquer parte vazia.</summary>
        private void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);   // WM_NCLBUTTONDOWN na barra de título
        }

        private static byte[] ReadAll(Stream s)
        {
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        private static void StyleButton(Button b, bool primary)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 76);
            b.BackColor = primary ? Accent : Back;
            b.ForeColor = primary ? Color.Black : Color.White;
            b.Font = new Font("Segoe UI Semibold", 9.5f);
            b.Cursor = Cursors.Hand;
        }

        private void PaintBar(object sender, PaintEventArgs e)
        {
            int w = (int)Math.Round(_bar.Width * Math.Max(0, Math.Min(1, _progress)));
            if (w <= 0) return;
            using (var brush = new LinearGradientBrush(new Rectangle(0, 0, w, _bar.Height), Accent, Color.FromArgb(255, 138, 0), 0f))
                e.Graphics.FillRectangle(brush, 0, 0, w, _bar.Height);
        }

        private void SetStatus(string status, string detail, double progress)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => SetStatus(status, detail, progress))); return; }
            _status.Text = status;
            _detail.Text = detail;
            _progress = progress;
            _percent.Text = _working ? $"{Math.Round(progress * 100)}%" : "";
            _bar.Invalidate();
            if (_working) _pc.Percent = progress * 100;
        }

        /// <summary>Fotos da janela para conferir a versão (--fotos pasta). Não baixa nada.</summary>
        public static void SavePhotos(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (bool failed in new[] { false, true })
                using (var form = new BootstrapForm { _photo = true })
                {
                    form.Show();
                    if (failed) form.Fail("Sem conexão com o servidor.", "Confira a sua internet e clique em Tentar de novo. Se continuar, use Baixar pelo site.");
                    else
                    {
                        form._working = true;
                        form._title.Text = "Baixando o MB Extreme";
                        form._action.Text = "Cancelar";
                        form.SetStatus("Baixando a versão 149", "124,0 de 200,3 MB · 21,4 MB/s · faltam 4 s", .62);
                    }
                    Application.DoEvents();
                    using (var image = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(image, new Rectangle(0, 0, form.Width, form.Height));
                        image.Save(Path.Combine(folder, failed ? "instalador-pequeno-2-erro.png" : "instalador-pequeno-1-baixando.png"));
                    }
                }
        }

        private bool _photo;

        private async void Start()
        {
            _working = true;
            _title.Text = "Baixando o MB Extreme";
            _site.Visible = false;
            _action.Text = "Cancelar";
            try
            {
                string file = await Task.Run(() => DownloadAsync(_cts.Token));
                SetStatus("Abrindo o instalador", "Confirme a permissão de administrador para instalar.", 1);
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                Close();
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) Fail("Download cancelado.", "Nada foi instalado.");
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Fail("A instalação não foi autorizada.", "Clique em Tentar de novo e aceite o pedido de administrador do Windows.");
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is WebException)
            {
                Fail("Sem conexão com o servidor.", "Confira a sua internet e clique em Tentar de novo. Se continuar, use Baixar pelo site.");
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                Fail("O download não terminou.", ex.Message);
            }
            catch (Exception ex)
            {
                Fail("Algo deu errado.", ex.Message);
            }
        }

        private void Fail(string status, string detail)
        {
            _working = false;
            _title.Text = "Não deu para baixar";
            SetStatus(status, detail, 0);
            _action.Text = _cts.IsCancellationRequested ? "Fechar" : "Tentar de novo";
            _site.Visible = true;
        }

        private async Task<string> DownloadAsync(CancellationToken token)
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("MBExtreme-Instalar/1.0");
                SetStatus("Procurando a versão mais nova", "Conectando ao servidor de downloads.", 0);
                // os dois repositórios (downloads e o principal): vale a maior compilação
                var all = new List<object>();
                foreach (string repository in new[] { Program.Repository, Program.FallbackRepository })
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/" + repository + "/releases?per_page=100");
                    request.Headers.Accept.ParseAdd("application/vnd.github+json");
                    var response = await http.SendAsync(request, token);
                    if (!response.IsSuccessStatusCode) continue;
                    var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(await response.Content.ReadAsStringAsync());
                    if (json is IEnumerable items) foreach (var item in items) all.Add(item);
                }
                if (all.Count == 0)
                    throw new InvalidDataException("O download ainda não está público. Baixe o instalador completo pelo site.");
                var choice = ReleasePicker.Pick(all);
                if (choice == null) throw new InvalidDataException("Nenhuma versão disponível para baixar agora.");

                string sha = choice.Sha256;
                if (!ReleasePicker.IsSha256(sha))
                    sha = ReleasePicker.ParseShaFile(await http.GetStringAsync(choice.Sha256Url))
                          ?? throw new InvalidDataException("Não foi possível conferir o arquivo (impressão digital ausente).");

                string folder = Path.Combine(Path.GetTempPath(), "MBExtreme-Instalar");
                Directory.CreateDirectory(folder);
                string target = Path.Combine(folder, ReleasePicker.SetupAsset);
                string partial = target + ".baixando";

                using (var download = await http.GetAsync(choice.Url, HttpCompletionOption.ResponseHeadersRead, token))
                {
                    download.EnsureSuccessStatusCode();
                    long total = download.Content.Headers.ContentLength ?? choice.Size;
                    using (var input = await download.Content.ReadAsStreamAsync())
                    using (var output = File.Create(partial))
                    using (var hash = SHA256.Create())
                    {
                        var buffer = new byte[81920];
                        long done = 0;
                        var clock = Stopwatch.StartNew();
                        int read;
                        while ((read = await input.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                        {
                            await output.WriteAsync(buffer, 0, read, token);
                            hash.TransformBlock(buffer, 0, read, null, 0);
                            done += read;
                            double speed = done / Math.Max(clock.Elapsed.TotalSeconds, 0.2);
                            string eta = total > 0 && speed > 0 ? $" · faltam {Math.Max(1, (int)((total - done) / speed))} s" : "";
                            SetStatus($"Baixando a versão {choice.Version}",
                                $"{done / 1048576.0:0.0} de {(total > 0 ? (total / 1048576.0).ToString("0.0") : "?")} MB · {speed / 1048576.0:0.0} MB/s{eta}",
                                total > 0 ? 0.95 * done / total : 0.5);
                        }
                        hash.TransformFinalBlock(new byte[0], 0, 0);
                        SetStatus("Conferindo o arquivo", "Garantindo que é o original, sem alterações.", 0.97);
                        string got = BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
                        if (got != sha)
                        {
                            output.Close();
                            File.Delete(partial);
                            throw new InvalidDataException("O arquivo baixado não confere com o original e foi apagado. Tente de novo.");
                        }
                    }
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(partial, target);
                return target;
            }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }

    /// <summary>O gabinete vazio: o lugar de cada peça acende conforme o download anda. O instalador completo monta as peças.</summary>
    internal sealed class PcControl : Control
    {
        private double _percent;

        public double Percent
        {
            set
            {
                if (Math.Abs(value - _percent) < .25) return;
                _percent = value;
                Invalidate();
            }
        }

        public PcControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform((float)(Width / PcBuildScene.Width), (float)(Height / PcBuildScene.Height));
            foreach (var s in PcBuildScene.BuildDownload(_percent))
                using (var path = Outline(s))
                {
                    if (path == null) continue;
                    if (s.Kind == PcShapeKind.Glow)
                    {
                        using (var glow = new PathGradientBrush(path) { CenterColor = ToColor(s.Fill), SurroundColors = new[] { Color.FromArgb(0, ToColor(s.Fill)) } })
                            g.FillPath(glow, path);
                        continue;
                    }
                    if (s.Fill >> 24 != 0) using (var brush = new SolidBrush(ToColor(s.Fill))) g.FillPath(brush, path);
                    if (s.Stroke >> 24 != 0)
                        using (var pen = new Pen(ToColor(s.Stroke), (float)s.Thickness) { LineJoin = LineJoin.Round })
                        {
                            if (s.Dashed) pen.DashPattern = new[] { 3f, 3f };
                            g.DrawPath(pen, path);
                        }
                }
        }

        private static Color ToColor(uint c) { return Color.FromArgb(unchecked((int)c)); }

        private static GraphicsPath Outline(PcShape s)
        {
            float x = (float)s.X, y = (float)s.Y, w = (float)s.Width, h = (float)s.Height, r = (float)s.Radius;
            var path = new GraphicsPath();
            switch (s.Kind)
            {
                case PcShapeKind.Circle:
                case PcShapeKind.Glow:
                    path.AddEllipse(x - r, y - r, 2 * r, 2 * r);
                    return path;
                case PcShapeKind.Rect:
                    if (r <= 0) { path.AddRectangle(new RectangleF(x, y, w, h)); return path; }
                    path.AddArc(x, y, 2 * r, 2 * r, 180, 90);
                    path.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
                    path.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90);
                    path.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90);
                    path.CloseFigure();
                    return path;
                case PcShapeKind.Poly:
                    var points = new PointF[s.Points.Length / 2];
                    for (int i = 0; i < points.Length; i++) points[i] = new PointF((float)s.Points[2 * i], (float)s.Points[2 * i + 1]);
                    path.AddLines(points);
                    if (s.Closed) path.CloseFigure();
                    return path;
                default:   // o texto só aparece com a peça montada, no instalador completo
                    path.Dispose();
                    return null;
            }
        }
    }
}
