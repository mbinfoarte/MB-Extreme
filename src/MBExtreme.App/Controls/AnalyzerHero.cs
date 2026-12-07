using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MBExtreme.Core.Diagnostics;
using MBExtreme.Core.Operations;
using MBExtreme.Core.Windows;
using MBExtreme.UI.Pages;

namespace MBExtreme.UI.Controls;

/// <summary>Anel de progresso desenhado na hora (nota de saúde, uso de memória e de disco).</summary>
internal sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(nameof(Percent), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, null, (_, v) => Math.Clamp((double)v, 0, 100)));

    /// <summary>Quanto do anel está cheio (0 a 100). Pode ser animado.</summary>
    public double Percent { get => (double)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public Brush Fill { get => _fill; set { _fill = value; InvalidateVisual(); } }
    private Brush _fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
    public double Thickness { get; set; } = 10;

    /// <summary>Muda na hora, cancelando uma animação em andamento (senão ela seguraria o valor antigo).</summary>
    public void Jump(double value)
    {
        BeginAnimation(PercentProperty, null);
        Percent = value;
    }

    /// <summary>Anima até o valor (ou muda na hora, com as animações desligadas).</summary>
    public void AnimateTo(double value) => Motion.To(this, PercentProperty, value);

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness * 2) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double r = size / 2 - Thickness / 2;
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), Thickness), center, r, r);
        double sweep = 360 * Percent / 100;
        if (sweep <= 0.1) return;
        var pen = new Pen(Fill, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (sweep >= 359.9) { dc.DrawEllipse(null, pen, center, r, r); return; }
        double start = -90, end = start + sweep;
        Point P(double deg) => new(center.X + r * Math.Cos(deg * Math.PI / 180), center.Y + r * Math.Sin(deg * Math.PI / 180));
        var fig = new PathFigure { StartPoint = P(start), IsClosed = false };
        fig.Segments.Add(new ArcSegment(P(end), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true));
        dc.DrawGeometry(null, pen, new PathGeometry(new[] { fig }));
    }
}

/// <summary>
/// Topo do Painel: a roda da saúde (estilo "fluxo de luz"). Durante a análise o raio corre do centro até cada verificação, o item
/// acende e o anel do centro enche com o andamento; no fim, a nota de saúde (0 a 100) no centro. Clicar num item mostra embaixo o
/// que ele achou, com "Corrigir" (marcado para o Corrigir tudo), "Resolver" (corrige só ele ou abre a tela certa) e "Ignorar".
/// A correção segue o mesmo caminho: o raio vai até o item que está sendo corrigido.
/// </summary>
internal sealed class AnalyzerHero : UserControl
{
    private static readonly Brush Yellow = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00));
    /// <summary>Tempo mínimo de cada item aceso na roda (as verificações rápidas terminam em milésimos e o raio não daria para ver).</summary>
    private static readonly TimeSpan MinStep = TimeSpan.FromMilliseconds(600);
    private readonly HealthWheelView _wheel = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly ContentControl _cleanHost = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _title = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _subtitle = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
    private readonly Border _detail = new() { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 16, 10), BorderThickness = new Thickness(1), Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
    /// <summary>Marcação "Corrigir" de cada achado (fica guardada ao trocar de item na roda).</summary>
    private readonly Dictionary<string, bool> _fixMarks = new();
    private IReadOnlyList<IDiagnosticCheck> _checks = Array.Empty<IDiagnosticCheck>();
    private CheckRun?[] _runs = Array.Empty<CheckRun?>();
    private readonly HashSet<int> _fixed = new();
    private int _working = -1;
    private bool _fixing;
    private CancellationTokenSource? _cts;
    private DiagnosticReport? _report;
    private bool _busy;

    public AnalyzerHero()
    {
        _subtitle.Foreground = Res("MutedBrush");
        _detail.Background = Res("Surface2Brush");
        _detail.BorderBrush = Res("BorderBrush");

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(_title);
        text.Children.Add(_subtitle);
        header.Children.Add(text);
        Grid.SetColumn(_cleanHost, 1);
        header.Children.Add(_cleanHost);

        var root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(_wheel);
        root.Children.Add(_detail);
        root.Children.Add(_actions);
        Content = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(22, 18, 22, 18), BorderThickness = new Thickness(1),
            BorderBrush = Res("BorderBrush"),
            Background = new RadialGradientBrush(Color.FromRgb(0x1A, 0x15, 0x05), Color.FromRgb(0x0C, 0x0C, 0x0E)) { RadiusX = 0.6, RadiusY = 0.6 },
            Child = root,
        };
        _wheel.NodeClicked += i =>
        {
            if (_busy) return;
            _wheel.Selected = i;
            ShowDetail(i);
        };
        _checks = HealthWheel.Order(WindowsChecks.All(AppServices.AllowedTweaks()));
        _runs = new CheckRun?[_checks.Count];
        ShowIdle();
    }

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private ISet<string> Ignored => new HashSet<string>(AppServices.Settings.IgnoredFindings);

    /// <summary>Os itens da roda com a situação de agora (aguardando, verificando, corrigindo, resultado).</summary>
    private void RefreshNodes()
    {
        var ignored = Ignored;
        var nodes = new List<WheelNode>(_checks.Count);
        for (int i = 0; i < _checks.Count; i++)
        {
            var check = _checks[i];
            string title = HealthWheel.ShortTitle(check.Id, check.Title);
            string glyph = CheckGlyph(check.Title);
            var run = _runs[i];
            if (i == _working)
                nodes.Add(new WheelNode(title, _fixing ? "Corrigindo..." : "Verificando...", WheelState.Pending, glyph, check.Title));
            else if (_fixed.Contains(i))
                nodes.Add(new WheelNode(title, "Corrigido", WheelState.Ok, glyph, check.Title));
            else if (run is null)
                nodes.Add(new WheelNode(title, _busy ? "Aguardando" : "Não analisado", WheelState.Pending, glyph, check.Title));
            else
                nodes.Add(new WheelNode(title, HealthWheel.StatusOf(run, ignored), HealthWheel.StateOf(run, ignored), glyph, check.Title));
        }
        _wheel.SetNodes(nodes);
        _wheel.Active = _working;
    }

    private void CenterIdle(string number, string caption, Brush color, bool button)
    {
        _wheel.Number.Text = number;
        _wheel.Number.Foreground = color;
        _wheel.Caption.Text = caption;
        if (!button) { _wheel.CenterButton.Content = null; return; }
        var analyze = new Button
        {
            Content = "Analisar", Style = (Style)Application.Current.FindResource("PrimaryButton"), Padding = new Thickness(18, 4, 18, 4), FontSize = 12.5,
            ToolTip = "Analisa o PC sem mudar nada (menos de um minuto)",
        };
        System.Windows.Automation.AutomationProperties.SetName(analyze, "Analisar o PC");
        analyze.Click += async (_, _) => await AnalyzeAsync();
        _wheel.CenterButton.Content = analyze;
    }

    private void ShowIdle()
    {
        _wheel.Core.Running = false;
        _wheel.Core.Accent = Color.FromRgb(0xFF, 0xC4, 0x00);
        _wheel.Core.Jump(100);
        CenterIdle("", "saúde do PC", Yellow, button: true);
        _wheel.Number.Visibility = Visibility.Collapsed;
        _title.Text = "Vamos deixar seu PC em dia?";
        _subtitle.Text = "Clique em Analisar no centro da roda. Nada é alterado durante a análise.";
        RefreshNodes();
        SetDetail(Muted("A análise confere cada item da roda, um de cada vez."));
        _actions.Children.Clear();
        var last = DiagnosticPage.History.Load().FirstOrDefault();
        if (last is not null)
            _actions.Children.Add(Muted($"Última análise: {last.Started.ToLocalTime():dd/MM HH:mm} · {last.Critical + last.Problems} problema(s), {last.Warnings} atenção"));
    }

    private static TextBlock Muted(string text) => new() { Text = text, FontSize = 11.5, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    private void SetDetail(UIElement content) => _detail.Child = content;

    private static string ActionGlyph(string text) => text switch
    {
        "Corrigir tudo" => "",
        "Criar conta grátis e corrigir" => "",
        "Analisar de novo" => "",
        "Análise profunda" => "",
        "Ver histórico" => "",
        "Parar análise" => "",
        _ => text.StartsWith("Mostrar ignorados") ? "" : "",
    };

    private Button Action(string text, bool primary, Func<Task> click, string? tip = null)
    {
        string glyph = ActionGlyph(text);
        var b = new Button
        {
            Content = glyph.Length > 0 ? GlassFx.IconContent(glyph, text) : text, Style = (Style)Application.Current.FindResource(primary ? "PrimaryButton" : "GhostButton"),
            Padding = new Thickness(14, 6, 14, 6), FontSize = 12.5, Margin = new Thickness(0, 0, 8, 0), ToolTip = tip,
        };
        b.Click += async (_, _) => await click();
        return b;
    }

    /// <summary>Mostra o item da vez: raio até ele, item aceso e o anel do centro com a porcentagem.</summary>
    private void Step(int index, int done, int total)
    {
        _working = index;
        double pct = 100.0 * done / Math.Max(1, total);
        _wheel.Core.AnimateTo(pct);
        _wheel.Number.Text = $"{pct:0}%";
        RefreshNodes();
        if (index >= 0 && index < _checks.Count)
            SetDetail(Muted((_fixing ? "Corrigindo: " : "Conferindo: ") + _checks[index].Title + "..."));
        _subtitle.Text = index >= 0 ? $"{(_fixing ? "Corrigindo" : "Verificando")} {done + 1} de {total} · {HealthWheel.ShortTitle(_checks[index].Id, _checks[index].Title)}" : "";
    }

    /// <summary>Análise rápida: as verificações rodam em ordem e a roda acompanha uma por uma.</summary>
    public async Task AnalyzeAsync()
    {
        if (_busy) return;
        _busy = true;
        _fixing = false;
        _fixed.Clear();
        _cleanHost.Content = null;
        _cts = new CancellationTokenSource();
        _checks = HealthWheel.Order(WindowsChecks.All(AppServices.AllowedTweaks()));
        _runs = new CheckRun?[_checks.Count];
        var arrived = new CheckRun?[_checks.Count];
        _wheel.Selected = -1;
        _wheel.Core.Running = true;
        _wheel.Core.Accent = Color.FromRgb(0xFF, 0xC4, 0x00);
        _wheel.Core.Jump(0);
        CenterIdle("0%", "verificando", Yellow, button: false);
        _wheel.Number.Visibility = Visibility.Visible;
        _title.Text = "Analisando seu PC...";
        _actions.Children.Clear();
        _actions.Children.Add(Action("Parar análise", false, () => { _cts?.Cancel(); return Task.CompletedTask; }));
        int total = _checks.Count, shown = 0;
        Step(0, 0, total);

        // a roda anda no ritmo da análise, mas cada item fica aceso pelo menos MinStep (parando, o resto passa direto)
        var since = DateTime.Now;
        var pacer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        pacer.Tick += (_, _) =>
        {
            while (shown < total && arrived[shown] is { } run && (DateTime.Now - since >= MinStep || _cts.IsCancellationRequested))
            {
                _runs[shown] = run;
                shown++;
                since = DateTime.Now;
                Step(shown < total ? shown : -1, shown, total);
                if (!_cts.IsCancellationRequested) break;
            }
        };
        pacer.Start();

        var token = _cts.Token;
        var index = _checks.Select((c, i) => (c.Id, i)).ToDictionary(x => x.Id, x => x.i);
        void OnCheck(CheckRun run) => Dispatcher.BeginInvoke(new System.Action(() => { if (index.TryGetValue(run.CheckId, out int i)) arrived[i] = run; }));
        try
        {
            var report = await Task.Run(() => DiagnosticPage.Runner.Run(_checks, false, null, token, forceFresh: true, onCheck: OnCheck));
            if (!report.Cancelled) DiagnosticPage.History.Add(report);
            _report = report;
            while (shown < total) await Task.Delay(50);
        }
        finally
        {
            pacer.Stop();
            _working = -1;
            _busy = false;
        }
        ShowResult();
    }

    private void ShowResult()
    {
        if (_report is null) { ShowIdle(); return; }
        var ignored = Ignored;
        for (int i = 0; i < _checks.Count; i++)
            _runs[i] = _report.Checks.FirstOrDefault(r => r.CheckId == _checks[i].Id) ?? _runs[i];
        int score = HealthScore.Of(_report.Findings, ignored);
        var color = HealthScore.Level(score) switch { 2 => Yellow, 1 => new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x1F)), _ => Res("BadBrush") };
        _wheel.Core.Running = false;
        _wheel.Core.Accent = color is SolidColorBrush sb ? sb.Color : Color.FromRgb(0xFF, 0xC4, 0x00);
        _wheel.Core.Jump(0);
        _wheel.Core.AnimateTo(score);
        CenterIdle("0", "saúde do PC", color, button: true);
        _wheel.Number.Visibility = Visibility.Visible;
        Motion.CountUp(_wheel.Number, 0, score);
        System.Windows.Automation.AutomationProperties.SetName(_wheel.Core, $"Saúde do PC: {score} de 100");

        var open = _report.Findings.Where(f => f.IsProblem && !ignored.Contains(f.Id)).ToList();
        _title.Text = _report.Cancelled ? "Análise parada antes do fim" : HealthScore.Headline(score);
        bool visitor = AppServices.License.IsVisitor;
        string when = $"Última análise: hoje às {_report.Finished.ToLocalTime():HH:mm}.";
        _subtitle.Text = open.Count == 0 ? "Nada para resolver. " + when
            : visitor ? $"Encontramos {open.Count} problema(s). Crie sua conta grátis para corrigir com um clique (e ganhe 3 dias do plano Gamer)."
            : $"{open.Count} item(ns) para resolver. Clique num item da roda para ver o que ele achou. " + when;

        ShowCleanup();
        RefreshNodes();
        // começa mostrando o item mais grave
        int pick = Enumerable.Range(0, _checks.Count).OrderByDescending(i => _runs[i] is { } r ? (int)HealthWheel.StateOf(r, ignored) : -1).FirstOrDefault();
        _wheel.Selected = pick;
        ShowDetail(pick);

        _actions.Children.Clear();
        var fixable = Fixable(ignored);
        if (visitor && open.Count > 0) _actions.Children.Add(Action("Criar conta grátis e corrigir", true, () => { VisitorStrip.SignIn(signUp: true); return Task.CompletedTask; }));
        else if (fixable.Count > 0) _actions.Children.Add(Action("Corrigir tudo", true, () => FixAsync(Fixable(Ignored).Where(f => _fixMarks.GetValueOrDefault(f.Id, f.IsProblem)).ToList())));
        _actions.Children.Add(Action("Analisar de novo", false, AnalyzeAsync));
        _actions.Children.Add(Action("Análise profunda", false, () => { MainWindow.Current?.Go("diagnose", autoStart: true, deep: true); return Task.CompletedTask; },
            "Imagem do Windows, arquivos do sistema e disco, só lendo (10 a 40 minutos). Abre no Painel inteligente."));
        _actions.Children.Add(Action("Ver histórico", false, () => { MainWindow.Current?.Go("diagnose"); return Task.CompletedTask; }));
        if (ignored.Count > 0)
            _actions.Children.Add(Action($"Mostrar ignorados ({ignored.Count})", false, () =>
            {
                AppServices.Settings.IgnoredFindings.Clear();
                AppServices.Settings.Save();
                ShowResult();
                return Task.CompletedTask;
            }));
        Motion.Cascade(_actions, 50);
    }

    /// <summary>Achados que o MB Extreme corrige sozinho (os que entram no Corrigir tudo).</summary>
    private List<Finding> Fixable(ISet<string> ignored) =>
        _runs.Where(r => r is not null).SelectMany(r => r!.Findings)
             .Where(f => f.Severity >= Severity.Info && f.Fix?.IsAutomatic == true && !ignored.Contains(f.Id)).ToList();

    /// <summary>O detalhe embaixo da roda: o que o item escolhido achou, com as ações.</summary>
    private void ShowDetail(int i)
    {
        if (i < 0 || i >= _checks.Count) { SetDetail(Muted("")); return; }
        var run = _runs[i];
        if (run is null) { SetDetail(Muted(_checks[i].Title + ": ainda não analisado.")); return; }
        SetDetail(CheckRow(run, interactive: !_busy));
    }

    /// <summary>
    /// Vassourinha quando a análise achou arquivos para limpar (mesmo com a nota em 100 ou o item ignorado):
    /// "Limpeza pendente: 729 MB" e o botão que já abre a Limpeza rodando.
    /// </summary>
    private void ShowCleanup()
    {
        var run = _report?.Checks.FirstOrDefault(r => r.Title.Contains("tempor", StringComparison.OrdinalIgnoreCase) || r.Title.Contains("lixo", StringComparison.OrdinalIgnoreCase));
        var finding = run?.Findings.FirstOrDefault(f => f.Severity >= Severity.Info);
        if (finding is null) { _cleanHost.Content = null; return; }
        var yellow = Color.FromRgb(0xFF, 0xC4, 0x00);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var broom = GlassFx.Broom(yellow, 22);
        broom.Margin = new Thickness(0, 0, 10, 0);
        broom.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(broom);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        text.Children.Add(new TextBlock { Text = "Limpeza pendente", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(yellow) });
        text.Children.Add(new TextBlock { Text = finding.Title, FontSize = 11.5, Foreground = Res("MutedBrush") });
        row.Children.Add(text);
        var clean = new Button { Content = "Limpar agora", Style = (Style)Application.Current.FindResource("PrimaryButton"), Padding = new Thickness(12, 4, 12, 4), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        clean.Click += (_, _) => MainWindow.Current?.Go("cleanup", autoStart: true);
        row.Children.Add(clean);
        var chip = new Border
        {
            Child = row, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 6, 8, 6), BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xC4, 0x00)), Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xC4, 0x00)),
        };
        GlassFx.Attach(chip, broom);
        _cleanHost.Content = chip;
        Motion.Enter(chip, fromY: 6);
    }

    /// <summary>Ícone de cada verificação pelo assunto (disco, limpeza, segurança, inicialização...).</summary>
    internal static string CheckGlyph(string title)
    {
        string t = title.ToLowerInvariant();
        if (t.Contains("smart") || t.Contains("saúde dos discos")) return "\uE95E";
        if (t.Contains("trim") || t.Contains("otimização") || t.Contains("desfrag")) return "\uEC4A";
        if (t.Contains("espaço") || t.Contains("disco")) return "\uEDA2";
        if (t.Contains("tempor") || t.Contains("cache") || t.Contains("lixo")) return "\uE74D";
        if (t.Contains("proteção do sistema") || t.Contains("restaura")) return "\uE81C";
        if (t.Contains("proteção") || t.Contains("antiv") || t.Contains("segura") || t.Contains("firewall")) return "\uE72E";
        if (t.Contains("abrem") || t.Contains("inicializa")) return "\uE7E8";
        if (t.Contains("ajuste")) return "\uE713";
        if (t.Contains("reinício") || t.Contains("reinicia")) return "\uE777";
        if (t.Contains("data") || t.Contains("hora")) return "\uE823";
        if (t.Contains("update") || t.Contains("atualiza")) return "\uE895";
        if (t.Contains("driver")) return "\uE896";
        if (t.Contains("memória")) return "\uE950";
        return "\uE9D9";
    }

    /// <summary>Uma linha por verificação: ícone, nome, o que achou e, no fim, as ações de cada achado.</summary>
    private UIElement CheckRow(CheckRun run, bool interactive)
    {
        var panel = new StackPanel();
        var ignored = Ignored;
        var findings = run.Findings.Where(f => f.Severity >= Severity.Info).ToList();
        if (findings.Count == 0)
        {
            bool notVerified = run.Status is CheckStatus.Unavailable or CheckStatus.Error or CheckStatus.Cancelled;
            panel.Children.Add(Line(notVerified ? "–" : "", notVerified ? Res("MutedBrush") : Yellow, run.Title,
                notVerified ? DiagnosticText.StatusText(run.Status) + (run.Note.Length > 0 ? " — " + run.Note : "") : "Nenhum problema encontrado",
                Res("MutedBrush"), null));
            return panel;
        }
        foreach (var f in findings)
        {
            bool isIgnored = ignored.Contains(f.Id);
            var (glyph, brush) = isIgnored ? ("", Res("MutedBrush"))
                : f.Severity switch
                {
                    Severity.Critical or Severity.Problem => ("", Res("BadBrush")),
                    Severity.Warning => ("", Yellow),
                    _ => ("", Res("MutedBrush")),
                };
            FrameworkElement? actions = interactive && !isIgnored ? Actions(f) : null;
            panel.Children.Add(Line(glyph, brush, run.Title, f.Title + (isIgnored ? " (ignorado)" : ""), isIgnored ? Res("MutedBrush") : brush, actions, f.Detail));
        }
        return panel;
    }

    private static Grid Line(string glyph, Brush glyphBrush, string title, string detail, Brush detailBrush, FrameworkElement? actions, string? tip = null)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // Ícone da fonte de ícones só quando é um símbolo dela; senão (emoji, texto) fica a fonte normal.
        // Nunca FontFamily = null: o WPF recusa ("'' não é um valor válido para a propriedade 'FontFamily'") e o programa fechava.
        var icon = new TextBlock { Text = glyph, FontSize = 12, Foreground = glyphBrush, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        if (glyph.Length == 1 && glyph[0] > '') icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        g.Children.Add(icon);
        var text = new StackPanel { ToolTip = tip };
        text.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = detail, FontSize = 11.5, Foreground = detailBrush, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        if (actions is not null) { Grid.SetColumn(actions, 2); g.Children.Add(actions); }
        return g;
    }

    private FrameworkElement Actions(Finding f)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (f.Fix?.IsAutomatic == true)
        {
            var box = new CheckBox { Content = "Corrigir", IsChecked = _fixMarks.GetValueOrDefault(f.Id, f.IsProblem), Foreground = Res("TextBrush"), FontSize = 11.5, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(box, "Corrigir no Corrigir tudo: " + f.Title);
            box.Click += (_, _) => _fixMarks[f.Id] = box.IsChecked == true;
            row.Children.Add(box);
        }
        if (f.Fix is { } fix)
        {
            var resolve = Small("Resolver", async () =>
            {
                if (fix.IsAutomatic) await FixAsync(new[] { f });
                else if (fix.Page is { } page) MainWindow.Current?.Go(page);
            });
            resolve.ToolTip = fix.Text;
            System.Windows.Automation.AutomationProperties.SetName(resolve, "Resolver: " + f.Title);
            row.Children.Add(resolve);
        }
        var ignore = Small("Ignorar", () =>
        {
            if (!AppServices.Settings.IgnoredFindings.Contains(f.Id)) AppServices.Settings.IgnoredFindings.Add(f.Id);
            AppServices.Settings.Save();
            ShowResult();
            return Task.CompletedTask;
        });
        ignore.ToolTip = "Não mostrar mais como problema (dá para voltar em \"Mostrar ignorados\").";
        System.Windows.Automation.AutomationProperties.SetName(ignore, "Ignorar: " + f.Title);
        row.Children.Add(ignore);
        return row;
    }

    private static Button Small(string text, Func<Task> click)
    {
        var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("SideFooterButton"), Margin = new Thickness(4, 0, 0, 0), FontSize = 11.5 };
        b.Click += async (_, _) => await click();
        return b;
    }

    /// <summary>
    /// Corrige pela fila, um item da roda de cada vez (o raio vai até o item que está sendo corrigido), com ponto de restauração antes;
    /// depois analisa de novo.
    /// </summary>
    private async Task FixAsync(IReadOnlyList<Finding> chosen)
    {
        if (_busy) return;
        if (AppServices.License.IsVisitor) { VisitorStrip.SignIn(signUp: true); return; }   // modo visitante: só analisa; corrigir pede a conta grátis
        if (chosen.Count == 0) { _subtitle.Text = "Marque \"Corrigir\" em pelo menos um item."; return; }
        // as operações leem o estado atual: monta uma vez e usa as mesmas na confirmação e na correção
        var plan = chosen.Select(f => (Finding: f, Ops: f.Fix!.Operations!())).ToList();
        var operations = plan.SelectMany(p => p.Ops).ToList();
        if (operations.Count == 0) { await AnalyzeAsync(); return; }
        string list = string.Join("\n", operations.Select(o => "• " + o.Info.Title + (o.Info.Reversible ? " (com volta)" : " (sem volta)")));
        if (MessageBox.Show($"O MB Extreme vai fazer, uma de cada vez:\n\n{list}\n\nAntes, cria um ponto de restauração do Windows. Continuar?",
                "Corrigir", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        // um grupo por item da roda, na ordem da roda
        int IndexOf(Finding f) => Array.FindIndex(_runs, r => r is not null && r.Findings.Contains(f));
        var groups = plan.GroupBy(p => IndexOf(p.Finding)).OrderBy(g => g.Key < 0 ? int.MaxValue : g.Key).ToList();

        _busy = true;
        _fixing = true;
        _fixed.Clear();
        _actions.Children.Clear();
        _wheel.Core.Running = true;
        _wheel.Core.Accent = Color.FromRgb(0xFF, 0xC4, 0x00);
        _wheel.Core.Jump(0);
        CenterIdle("0%", "corrigindo", Yellow, button: false);
        _title.Text = "Corrigindo...";
        _subtitle.Text = "Criando um ponto de restauração...";
        bool reboot = false;
        try
        {
            if (chosen.Any(f => f.Fix!.ChangesSystem))
                await Task.Run(() => RestorePointService.TryCreate("MB Extreme - antes das correções do Painel"));
            for (int k = 0; k < groups.Count; k++)
            {
                var g = groups[k];
                var started = DateTime.Now;
                if (g.Key >= 0) Step(g.Key, k, groups.Count);
                var ops = g.SelectMany(p => p.Ops).ToList();
                var results = await Task.Run(() => OperationQueue.Shared.Run(ops, UiProgress.Text(t => SetDetail(Muted(t))), CancellationToken.None));
                reboot |= results.Any(r => r.State == OperationState.RebootRequired);
                var rest = MinStep - (DateTime.Now - started);
                if (rest > TimeSpan.Zero) await Task.Delay(rest);
                if (g.Key >= 0) _fixed.Add(g.Key);
                Step(-1, k + 1, groups.Count);
            }
            if (reboot) MessageBox.Show("Pronto. Reinicie o computador para terminar algumas correções.", "Corrigir", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (InvalidOperationException ex)
        {
            MessageBox.Show(ex.Message, "Corrigir", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _working = -1;
            _fixing = false;
            _busy = false;
        }
        await AnalyzeAsync();
    }
}
