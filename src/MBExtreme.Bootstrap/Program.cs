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

namespace MBExtreme.Bootstrap
{
    internal static class Program
    {
        public const string Repository = "mbinfoarte/MB-Extreme-Download";

        /// <summary>Reserva: enquanto as versões ainda saem no repositório principal.</summary>
        public const string FallbackRepository = "mbinfoarte/MB-Extreme";
        public const string ReleasesPage = "https://github.com/" + Repository + "/releases";

        [STAThread]
        private static void Main()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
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

        private readonly GearControl _gear = new GearControl();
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
            ClientSize = new Size(400, 430);
            BackColor = Back;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }

            using (var stream = typeof(BootstrapForm).Assembly.GetManifestResourceStream("logo.png"))
                if (stream != null) _gear.Logo = Image.FromStream(new MemoryStream(ReadAll(stream)));
            _gear.SetBounds(105, 22, 190, 190);
            _title.SetBounds(20, 222, 360, 34);
            _title.TextAlign = ContentAlignment.MiddleCenter;
            _title.Font = new Font("Segoe UI Semibold", 16f);
            _title.ForeColor = Color.White;

            _status.SetBounds(28, 266, 284, 24);
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _percent.SetBounds(312, 266, 60, 24);
            _percent.TextAlign = ContentAlignment.MiddleRight;
            _percent.ForeColor = Accent;
            _percent.Font = new Font("Segoe UI Semibold", 9.5f);
            _bar.SetBounds(28, 296, 344, 3);
            _bar.BackColor = Surface;
            _bar.Paint += PaintBar;
            _detail.SetBounds(28, 306, 344, 58);
            _detail.ForeColor = Muted;
            _detail.Font = new Font("Segoe UI", 8.75f);

            StyleButton(_action, primary: true);
            _action.SetBounds(232, 374, 140, 34);
            _action.Click += (s, e) => { if (_working) _cts.Cancel(); else if (_cts.IsCancellationRequested) Close(); else Start(); };
            StyleButton(_site, primary: false);
            _site.SetBounds(28, 374, 140, 34);
            _site.Text = "Baixar pelo site";
            _site.Visible = false;
            _site.Click += (s, e) => OpenUrl(Program.ReleasesPage);

            // o X fica sempre: a janela não tem mais a barra do Windows
            var close = new Button { Text = "✕", Bounds = new Rectangle(358, 8, 34, 34), AccessibleName = "Fechar" };
            StyleButton(close, primary: false);
            close.FlatAppearance.BorderSize = 0;
            close.ForeColor = Muted;
            close.Click += (s, e) => Close();

            Controls.AddRange(new Control[] { close, _gear, _title, _status, _percent, _bar, _detail, _site, _action });
            foreach (Control part in new Control[] { this, _gear, _title, _status, _detail }) part.MouseDown += Drag;
            Load += (s, e) => Round();
            Resize += (s, e) => Round();
            Shown += (s, e) => Start();
            FormClosing += (s, e) => _cts.Cancel();
        }

        private void Round()
        {
            if (ClientSize.Width < 1) return;
            int d = 44 * ClientSize.Width / 400;   // acompanha a escala da tela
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
            using (var brush = new SolidBrush(Accent))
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
        }

        private async void Start()
        {
            _working = true;
            _gear.Spinning = true;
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
            _gear.Spinning = false;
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

    /// <summary>Engrenagem amarela com o logo: a de fora gira e o anel de dentro gira ao contrário.</summary>
    internal sealed class GearControl : Control
    {
        private const int Teeth = 14;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 30 };
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public Image Logo { get; set; }

        /// <summary>Gira só enquanto trabalha (e se as animações do Windows estiverem ligadas).</summary>
        public bool Spinning { set { _timer.Enabled = value && SystemInformation.IsMenuAnimationEnabled; Invalidate(); } }

        public GearControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            _timer.Tick += (s, e) => Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            double t = _clock.Elapsed.TotalSeconds;
            float scale = Math.Min(Width, Height) / 300f;
            var origin = new Matrix();
            origin.Translate(Width / 2f, Height / 2f);
            origin.Scale(scale, scale);

            g.Transform = origin;
            g.RotateTransform((float)(t / 7 % 1 * 360));
            var points = new List<PointF>();
            for (int i = 0; i < Teeth; i++)
                foreach (var corner in new[] { new[] { 0.0, 118 }, new[] { .12, 143 }, new[] { .42, 143 }, new[] { .54, 118 } })
                {
                    double angle = (i + corner[0]) / Teeth * 2 * Math.PI;
                    points.Add(new PointF((float)(corner[1] * Math.Cos(angle)), (float)(corner[1] * Math.Sin(angle))));
                }
            using (var yellow = new SolidBrush(Color.FromArgb(255, 196, 0))) g.FillPolygon(yellow, points.ToArray());
            using (var ring = new Pen(Color.FromArgb(199, 148, 0), 3)) g.DrawEllipse(ring, -106, -106, 212, 212);
            using (var dark = new SolidBrush(Color.FromArgb(11, 11, 12))) g.FillEllipse(dark, -92, -92, 184, 184);

            g.Transform = origin;
            g.RotateTransform((float)(-t / 4 % 1 * 360));
            using (var dash = new Pen(Color.FromArgb(190, 255, 196, 0), 2.5f) { DashPattern = new[] { 36f, 14f, 8f, 14f } }) g.DrawEllipse(dash, -80, -80, 160, 160);

            g.Transform = origin;
            if (Logo != null) g.DrawImage(Logo, -54, -54, 108, 108);
            origin.Dispose();
        }
    }
}
