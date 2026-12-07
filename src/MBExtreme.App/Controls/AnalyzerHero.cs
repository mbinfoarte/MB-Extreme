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
/// acende e o anel do centro enche com o andamento; no fim, a nota de saúde (0 a 100) e o botão "Corrigir" no centro. Cada item
/// mostra embaixo do nome as suas ações ("Corrigir" ou "Resolver", "Ignorar", "Mostrar de novo"). A correção segue o mesmo
/// caminho: o raio vai até o item que está sendo corrigido e, no fim, a análise roda de novo.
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
    /// <summary>Marcação "Corrigir" de cada achado (fica guardada ao trocar de item na roda).</summary>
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

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(_title);
        text.Children.Add(_subtitle);
        header.Children.Add(text);
        Grid.SetColumn(_cleanHost, 1);
        header.Children.Add(_cleanHost);

        // só o título e a roda: o botão principal fica no centro e as ações de cada item, embaixo do nome dele
        var root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(_wheel);
        Content = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(22, 18, 22, 8), BorderThickness = new Thickness(1),
            BorderBrush = Res("BorderBrush"),
            Background = new RadialGradientBrush(Color.FromRgb(0x1A, 0x15, 0x05), Color.FromRgb(0x0C, 0x0C, 0x0E)) { RadiusX = 0.6, RadiusY = 0.6 },
            Child = root,
        };
        _wheel.NodeClicked += i =>
        {
            if (_busy) return;
            _wheel.Selected = i;
            if (i >= 0 && i < _checks.Count && _runs[i] is { } run) _subtitle.Text = Describe(run);
        };
        _wheel.ActionsFor = NodeActionsView;
        _checks = HealthWheel.Order(WindowsChecks.All(AppServices.AllowedTweaks()));
        _runs = new CheckRun?[_checks.Count];
        ShowIdle();
    }

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private ISet<string> Ignored => new HashSet<string>(AppServices.Settings.IgnoredFindings);

    /// <summary>O que um item achou, numa frase (aparece embaixo do título quando a pessoa clica no item).</summary>
    private string Describe(CheckRun run)
    {
        var ignored = Ignored;
        var open = run.Findings.Where(f => f.Severity >= Severity.Info && !ignored.Contains(f.Id)).ToList();
        if (open.Count == 0) return run.Title + ": " + (run.Status is CheckStatus.Unavailable or CheckStatus.Error or CheckStatus.Cancelled ? "não deu para verificar." : "nenhum problema encontrado.");
        var f = open.OrderByDescending(x => x.Severity).First();
        return run.Title + ": " + f.Title + (f.Detail.Length > 0 ? ". " + f.Detail : "") + (open.Count > 1 ? $" (+{open.Count - 1})" : "");
    }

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
                nodes.Add(new WheelNode(title, HealthWheel.StatusOf(run, ignored), HealthWheel.StateOf(run, ignored), glyph, _busy ? check.Title : Describe(run)));
        }
        _wheel.SetNodes(nodes);
        _wheel.Active = _working;
    }

    /// <summary>Botão do centro: Analisar, Corrigir ou Parar (durante a correção, nenhum).</summary>
    private void SetCenter()
    {
        var action = HealthWheel.Center(_busy && !_fixing, _fixing, _busy ? 0 : HealthWheel.CenterFixes(_runs, Ignored).Count);
        if (action == CenterAction.None) { _wheel.CenterButton.Content = null; return; }
        var (label, tip) = action switch
        {
            CenterAction.Stop => ("Parar", "Para a análise. Nada foi mudado no PC."),
            CenterAction.Fix => ("Corrigir", "Corrige os itens marcados na roda, um de cada vez, com ponto de restauração antes."),
            _ => ("Analisar", "Analisa o PC sem mudar nada (menos de um minuto)."),
        };
        var b = new Button
        {
            Content = label, Style = (Style)Application.Current.FindResource(action == CenterAction.Stop ? "GhostButton" : "PrimaryButton"),
            Padding = new Thickness(18, 4, 18, 4), FontSize = 12.5, ToolTip = tip,
        };
        System.Windows.Automation.AutomationProperties.SetName(b, label == "Corrigir" ? "Corrigir o PC" : label == "Parar" ? "Parar a análise" : "Analisar o PC");
        b.Click += async (_, _) =>
        {
            if (action == CenterAction.Stop) _cts?.Cancel();
            else if (action == CenterAction.Fix) await FixAsync(HealthWheel.CenterFixes(_runs, Ignored));
            else await AnalyzeAsync();
        };
        _wheel.CenterButton.Content = b;
    }

    private void CenterText(string number, string caption, Brush color)
    {
        _wheel.Number.Text = number;
        _wheel.Number.Foreground = color;
        _wheel.Caption.Text = caption;
    }

    private void ShowIdle()
    {
        _wheel.Core.Running = false;
        _wheel.Core.Accent = Color.FromRgb(0xFF, 0xC4, 0x00);
        _wheel.Core.Jump(100);
        CenterText("", "saúde do PC", Yellow);
        _wheel.Number.Visibility = Visibility.Collapsed;
        _title.Text = "Vamos deixar seu PC em dia?";
        var last = DiagnosticPage.History.Load().FirstOrDefault();
        _subtitle.Text = "Clique em Analisar no centro da roda. Nada é alterado durante a análise." +
            (last is null ? "" : $" Última análise: {last.Started.ToLocalTime():dd/MM HH:mm}.");
        RefreshNodes();
        SetCenter();
    }

    /// <summary>Botões pequenos embaixo do nome do item: Corrigir ou Resolver, Ignorar, ou Mostrar de novo.</summary>
    private FrameworkElement? NodeActionsView(int i)
    {
        if (_busy || i < 0 || i >= _runs.Length || _runs[i] is not { } run || _fixed.Contains(i)) return null;
        var a = HealthWheel.ActionsOf(run, Ignored);
        if (a.Main == NodeMain.None && !a.CanIgnore && !a.CanShowAgain) return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        string name = HealthWheel.ShortTitle(run.CheckId, run.Title);
        if (a.Main == NodeMain.Fix)
            row.Children.Add(Chip("Corrigir", true, "Corrigir: " + name, () => FixAsync(a.Open.Where(f => f.Fix?.IsAutomatic == true).ToList())));
        else if (a.Main == NodeMain.Resolve && a.Page is { } page)
            row.Children.Add(Chip("Resolver", true, "Resolver: " + name, () => { MainWindow.Current?.Go(page); return Task.CompletedTask; }));
        if (a.CanIgnore)
            row.Children.Add(Chip("Ignorar", false, "Ignorar: " + name, () => SetIgnored(a.Open, true)));
        else if (a.CanShowAgain)
            row.Children.Add(Chip("Mostrar de novo", false, "Mostrar de novo: " + name, () => SetIgnored(a.Ignored, false)));
        return row;
    }

    private Task SetIgnored(IEnumerable<Finding> findings, bool ignore)
    {
        foreach (var f in findings)
        {
            AppServices.Settings.IgnoredFindings.Remove(f.Id);
            if (ignore) AppServices.Settings.IgnoredFindings.Add(f.Id);
        }
        AppServices.Settings.Save();
        ShowResult();
        return Task.CompletedTask;
    }

    /// <summary>Botão pequeno em pílula: amarelo (principal) ou contorno.</summary>
    private static Button Chip(string text, bool primary, string name, Func<Task> click)
    {
        var yellow = Color.FromRgb(0xFF, 0xC4, 0x00);
        var b = new Button
        {
            Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 6, 0), Focusable = true,
            Template = ChipTemplate(primary ? new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xC4, 0x00)) : Brushes.Transparent,
                                    primary ? new SolidColorBrush(yellow) : new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF))),
            Content = new TextBlock { Text = text, FontSize = 11, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = primary ? new SolidColorBrush(yellow) : Res("MutedBrush") },
        };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += async (_, _) => await click();
        return b;
    }

    private static ControlTemplate ChipTemplate(Brush background, Brush border)
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, background);
        bd.SetValue(Border.BorderBrushProperty, border);
        bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        bd.SetValue(Border.PaddingProperty, new Thickness(9, 1, 9, 2));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        bd.AppendChild(cp);
        t.VisualTree = bd;
        return t;
    }

    /// <summary>Mostra o item da vez: raio até ele, item aceso e o anel do centro com a porcentagem.</summary>
    private void Step(int index, int done, int total)
    {
        _working = index;
        double pct = 100.0 * done / Math.Max(1, total);
        _wheel.Core.AnimateTo(pct);
        _wheel.Number.Text = $"{pct:0}%";
        RefreshNodes();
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
        CenterText("0%", "verificando", Yellow);
        _wheel.Number.Visibility = Visibility.Visible;
        _title.Text = "Analisando seu PC...";
        SetCenter();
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
        CenterText("0", "saúde do PC", color);
        _wheel.Number.Visibility = Visibility.Visible;
        Motion.CountUp(_wheel.Number, 0, score);
        System.Windows.Automation.AutomationProperties.SetName(_wheel.Core, $"Saúde do PC: {score} de 100");

        var open = _report.Findings.Where(f => f.IsProblem && !ignored.Contains(f.Id)).ToList();
        int fixes = HealthWheel.CenterFixes(_runs, ignored).Count;
        _title.Text = _report.Cancelled ? "Análise parada antes do fim" : HealthScore.Headline(score);
        bool visitor = AppServices.License.IsVisitor;
        string when = $"Última análise: hoje às {_report.Finished.ToLocalTime():HH:mm}.";
        _subtitle.Text = open.Count == 0 ? "Nada para resolver. " + when
            : visitor ? $"Encontramos {open.Count} problema(s). Crie sua conta grátis para corrigir com um clique (e ganhe 3 dias do plano Gamer)."
            : fixes > 0 ? $"{open.Count} item(ns) para resolver. Clique em Corrigir no centro da roda, ou corrija um item de cada vez. " + when
            : $"{open.Count} item(ns) para resolver. Use o botão embaixo de cada item. " + when;

        ShowCleanup();
        RefreshNodes();
        _wheel.Selected = -1;
        SetCenter();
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

    /// <summary>
    /// Corrige pela fila, um item da roda de cada vez (o raio vai até o item que está sendo corrigido), com ponto de restauração antes;
    /// depois analisa de novo.
    /// </summary>
    private async Task FixAsync(IReadOnlyList<Finding> chosen)
    {
        if (_busy) return;
        if (AppServices.License.IsVisitor) { VisitorStrip.SignIn(signUp: true); return; }   // modo visitante: só analisa; corrigir pede a conta grátis
        if (chosen.Count == 0) { _subtitle.Text = "Nada para corrigir sozinho agora."; return; }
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
        _wheel.Selected = -1;
        _wheel.Core.Running = true;
        _wheel.Core.Accent = Color.FromRgb(0xFF, 0xC4, 0x00);
        _wheel.Core.Jump(0);
        CenterText("0%", "corrigindo", Yellow);
        _wheel.Number.Visibility = Visibility.Visible;
        SetCenter();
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
                var results = await Task.Run(() => OperationQueue.Shared.Run(ops, UiProgress.Text(_ => { }), CancellationToken.None));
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
