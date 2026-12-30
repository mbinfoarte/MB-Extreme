using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MBExtreme.Core.Gamepads;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Controle · Ajustes finos: um pronto por tipo de jogo, zona morta e sensibilidade e a troca de botões. Em "Mais ajustes": zona morta interna e externa, curva personalizada, força vertical, suavização e anti-retorno por analógico;
/// zona morta, curso e gatilho sensível por gatilho; zona morta, filtro e inversão do giroscópio. Tudo com prévia ao vivo
/// (o ponto cinza é o controle de verdade, o amarelo é o que o jogo recebe). Vale na emulação (controle virtual).
/// </summary>
internal sealed class MbTunePage : MbControlPageBase
{
    private readonly EmulationSettings _e = AppServices.Settings.Emulation;
    private readonly PadFilter _filter = new(), _gyroFilter = new();
    private readonly StickTunePreview _stickPreview = new() { Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TriggerTunePreview _l2 = new(), _r2 = new();
    private readonly TextBlock _l2Text = Small(), _r2Text = Small(), _gyroText = Small();
    private readonly StackPanel _stickBody = new();
    private readonly System.Windows.Threading.DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private bool _right;
    private long _last;

    // ------------------------------------------------------------ a tela simples

    private static readonly (string Label, string Profile)[] Quick = { ("Tiro (FPS)", "Tiro (FPS)"), ("Futebol", "Esporte (futebol)"), ("Corrida", "Corrida") };

    /// <summary>Botões que dá para trocar: nome no PlayStation e no Xbox. Os 10 primeiros ficam na tela; o resto em Mais ajustes.</summary>
    private static readonly (PadButtons Button, string Ps, string Xbox)[] Buttons =
    {
        (PadButtons.Cross, "✕", "A"), (PadButtons.Circle, "○", "B"), (PadButtons.Square, "□", "X"), (PadButtons.Triangle, "△", "Y"), (PadButtons.L1, "L1", "LB"),
        (PadButtons.R1, "R1", "RB"), (PadButtons.L2, "L2", "LT"), (PadButtons.R2, "R2", "RT"), (PadButtons.L3, "L3", "LS"), (PadButtons.R3, "R3", "RS"),
        (PadButtons.Up, "Cima", "Cima"), (PadButtons.Down, "Baixo", "Baixo"), (PadButtons.Left, "Esquerda", "Esquerda"), (PadButtons.Right, "Direita", "Direita"),
        (PadButtons.Create, "Create", "Back"), (PadButtons.Options, "Options", "Start"), (PadButtons.PS, "PS", "Guia"), (PadButtons.Touchpad, "Touchpad", "Touchpad"),
    };

    private readonly ContentControl _simple = new(), _remap = new();
    private readonly StackPanel _moreBox = new() { Visibility = Visibility.Collapsed };
    private readonly Button _more = PadUi.Button("Mais ajustes");
    private readonly TextBlock _note = PadUi.Muted("", 12);
    private readonly StickTunePreview _leftCircle = Circle(), _rightCircle = Circle();
    private PadButtons? _capture;
    private bool _released;
    private DateTime _captureUntil;

    private static StickTunePreview Circle() => new() { CircleOnly = true, Width = 112, Height = 112, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };

    public MbTunePage()
    {
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); AppServices.Settings.Save(); };
        _e.L2 ??= new TriggerTuning();
        _e.R2 ??= new TriggerTuning();
        Body.Children.Add(_simple);
        Body.Children.Add(_remap);
        var foot = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        _more.Click += (_, _) =>
        {
            bool open = _moreBox.Visibility != Visibility.Visible;
            _moreBox.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            _more.Content = open ? "Mostrar menos" : "Mais ajustes";
            if (open) BuildMore();
        };
        DockPanel.SetDock(_more, Dock.Left);
        foot.Children.Add(_more);
        _note.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(_note);
        Body.Children.Add(foot);
        Body.Children.Add(_moreBox);
        Action refresh = () => Dispatcher.BeginInvoke(new Action(Rebuild));
        Loaded += (_, _) => { PadProfileHub.Changed += refresh; Rebuild(); };
        Unloaded += (_, _) => { PadProfileHub.Changed -= refresh; _capture = null; if (_saveTimer.IsEnabled) { _saveTimer.Stop(); AppServices.Settings.Save(); } };
        Rebuild();
    }

    private void Rebuild()
    {
        _simple.Content = Simple();
        BuildRemap();
        if (_moreBox.Visibility == Visibility.Visible) BuildMore();
        _note.Text = AppServices.Emulation.Running ? "Já está valendo no jogo." : "Vale quando a emulação estiver ligada.";
    }

    private UIElement Simple()
    {
        var root = new StackPanel();
        var active = PadProfileHub.Active;
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var save = PadUi.Button("Salvar", primary: true);
        save.Margin = new Thickness(0);
        save.Padding = new Thickness(22, 8, 22, 8);
        save.Click += (_, _) => SaveProfile();
        DockPanel.SetDock(save, Dock.Right);
        top.Children.Add(save);
        var start = PadParts.Title("Comece por um pronto", 14.5);
        start.Margin = new Thickness(0, 0, 14, 0);
        top.Children.Add(start);
        var options = new WrapPanel();
        void Add(string text, bool on, Action click)
        {
            var o = PadParts.Option(text, on, click);
            o.MinWidth = 118;
            o.Margin = new Thickness(0, 0, 8, 0);
            options.Children.Add(o);
        }
        foreach (var (label, profile) in Quick)
            Add(label, active?.Name == profile, () => { if (PadProfileHub.All().FirstOrDefault(p => p.Name == profile) is { } p) PadProfileHub.Activate(p); });
        Add("Padrão", active is null, ResetAll);
        if (active is not null && Quick.All(q => q.Profile != active.Name)) Add(active.Name, true, () => { });
        top.Children.Add(options);
        root.Children.Add(top);

        _leftCircle.Tuning = _e.Left;
        _rightCircle.Tuning = _e.Right;
        root.Children.Add(PadUi.Columns((Stick("Analógico esquerdo", _leftCircle, _e.Left), 1), (Stick("Analógico direito", _rightCircle, _e.Right), 1)));

        var triggers = Row("Gatilhos: zona morta", 0, 30, _e.L2!.Deadzone ?? _e.TriggerDeadzone, v => { _e.TriggerDeadzone = v; _e.L2!.Deadzone = _e.R2!.Deadzone = null; });
        var gyro = new DockPanel();
        var toggle = PadParts.Small(_e.GyroAim ? "Desligar" : "Ligar", () => { _e.GyroAim = !_e.GyroAim; Save(); Rebuild(); }, primary: !_e.GyroAim);
        toggle.VerticalAlignment = VerticalAlignment.Center;
        toggle.Margin = new Thickness(6, 0, 0, 0);
        toggle.ToolTip = "Mirar mexendo o controle (PS4 e PS5)";
        DockPanel.SetDock(toggle, Dock.Right);
        gyro.Children.Add(toggle);
        gyro.Children.Add(Row("Giroscópio: sensibilidade", 1, 100, _e.GyroSensitivity, v => _e.GyroSensitivity = v));
        var pair = PadUi.Columns((triggers, 1), (gyro, 1));
        pair.Margin = new Thickness(0, 0, 0, 6);
        root.Children.Add(pair);
        return root;
    }

    private Border Row(string label, int min, int max, int value, Action<int> set)
    {
        var row = PadUi.SliderRow(label, min, max, value, v => $"{v:0}%", v => { set((int)v); Save(); });
        row.Margin = new Thickness(0, 0, 0, 8);
        return row;
    }

    private Border Stick(string title, StickTunePreview circle, StickTuning t)
    {
        UiTree.Free(circle);
        var g = new DockPanel();
        DockPanel.SetDock(circle, Dock.Left);
        g.Children.Add(circle);
        var sliders = new StackPanel();
        sliders.Children.Add(Row("Zona morta", 0, 30, t.Deadzone, v => t.Deadzone = v));
        sliders.Children.Add(Row("Sensibilidade", 50, 150, t.Sensitivity, v => t.Sensitivity = v));
        g.Children.Add(sliders);
        var st = new StackPanel();
        var head = PadParts.Title(title, 14.5);
        head.Margin = new Thickness(0, 0, 0, 8);
        st.Children.Add(head);
        st.Children.Add(g);
        return PadParts.Card(st);
    }

    /// <summary>Volta analógicos, gatilhos e giroscópio ao padrão (os botões trocados e o controle virtual escolhido continuam).</summary>
    private void ResetAll()
    {
        var fresh = new EmulationSettings();
        _e.Left = fresh.Left; _e.Right = fresh.Right; _e.L2 = new TriggerTuning(); _e.R2 = new TriggerTuning(); _e.TriggerDeadzone = fresh.TriggerDeadzone;
        _e.GyroDeadzone = fresh.GyroDeadzone; _e.GyroSmoothing = fresh.GyroSmoothing; _e.GyroInvertX = false; _e.GyroInvertY = false;
        _e.GyroVertical = fresh.GyroVertical; _e.GyroSensitivity = fresh.GyroSensitivity;
        AppServices.Settings.PadActiveProfile = "";
        AppServices.Settings.Save();
        Rebuild();
    }

    private void SaveProfile()
    {
        var active = PadProfileHub.Active;
        bool mine = active is not null && AppServices.Settings.PadProfiles.Any(p => p.Name == active.Name);
        var dialog = new FormDialog(Window.GetWindow(this), "Salvar perfil", "Guarda os analógicos e os gatilhos do jeito que estão agora.", "Salvar");
        var name = dialog.Text("Nome do perfil", mine ? active!.Name : "Meu perfil", 40);
        dialog.Validator = () => name().Trim().Length == 0 ? "Dê um nome ao perfil." : null;
        if (dialog.ShowDialog() != true) return;
        string n = name().Trim();
        var list = AppServices.Settings.PadProfiles;
        var saved = list.FirstOrDefault(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase))?.Clone() ?? new PadProfile { GameType = active?.GameType ?? "", Vibration = active?.Vibration ?? 100 };
        saved.Name = n;
        (saved.Deadzone, saved.AntiDeadzone, saved.Sensitivity, saved.Curve) = (_e.Left.Deadzone, _e.Left.AntiDeadzone, _e.Left.Sensitivity, _e.Left.Curve == StickCurve.Personalizada ? StickCurve.Linear : _e.Left.Curve);
        (saved.RightDeadzone, saved.RightSensitivity) = (_e.Right.Deadzone, _e.Right.Sensitivity);
        saved.TriggerDeadzone = _e.L2!.Deadzone ?? _e.TriggerDeadzone;
        list.RemoveAll(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase));
        list.Add(saved);
        // só marca como em uso: aplicar de novo apagaria os ajustes avançados que não vão no perfil
        AppServices.Settings.PadActiveProfile = n;
        AppServices.Settings.Save();
        Rebuild();
    }

    // ------------------------------------------------------------ trocar botões

    private static string NameOf(PadButtons b)
    {
        var row = Buttons.FirstOrDefault(x => x.Button == b);
        return row.Ps is null ? b.ToString() : AppServices.Pads.Current?.XInputSlot is not null ? row.Xbox : row.Ps;
    }

    private void BuildRemap()
    {
        var st = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var reset = PadParts.Small("Voltar ao padrão", () => { _capture = null; _e.Remap.Clear(); Save(); Rebuild(); });
        reset.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(reset, Dock.Right);
        head.Children.Add(reset);
        head.Children.Add(PadParts.Title("Trocar botões"));
        var how = PadUi.Muted("Clique em Trocar e aperte o botão no controle", 12.5);
        how.VerticalAlignment = VerticalAlignment.Center;
        how.Margin = new Thickness(12, 0, 0, 0);
        head.Children.Add(how);
        st.Children.Add(head);
        st.Children.Add(PadParts.Tiles(5, 8, Buttons.Take(10).Select(b => RemapCell(b.Button)).ToList()));
        _remap.Content = PadParts.Card(st);
    }

    private UIElement RemapCell(PadButtons button)
    {
        string to = _e.Remap.TryGetValue(button.ToString(), out string? t) ? t : "";
        bool changed = to.Length > 0 && to != button.ToString(), waiting = _capture == button;
        var row = new DockPanel();
        var swap = PadParts.Small(waiting ? "Cancelar" : "Trocar", () =>
        {
            if (AppServices.Pads.Current is null) { _note.Text = "Conecte o controle para trocar os botões."; return; }
            _capture = _capture == button ? null : button;
            _released = false;
            _captureUntil = DateTime.Now.AddSeconds(8);
            BuildRemap();
        });
        swap.Padding = new Thickness(8, 3, 8, 3);
        swap.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(swap, Dock.Right);
        row.Children.Add(swap);
        var line = new TextBlock { FontSize = 13.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        line.Inlines.Add(new System.Windows.Documents.Run(NameOf(button)));
        line.Inlines.Add(new System.Windows.Documents.Run("  →  ") { Foreground = new SolidColorBrush(PadParts.Yellow) });
        string target = waiting ? "aperte..." : !changed ? NameOf(button) : to == "None" ? "nada" : Enum.TryParse<PadButtons>(to, out var b) ? NameOf(b) : to;
        var end = new System.Windows.Documents.Run(target);
        if (changed || waiting) end.Foreground = new SolidColorBrush(PadParts.Yellow);
        line.Inlines.Add(end);
        row.Children.Add(line);
        return new Border { Background = PadUi.Res("Surface2Brush"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 8, 8), Child = row };
    }

    /// <summary>Espera soltar tudo e pega o próximo botão apertado no controle.</summary>
    private void Capture(PadState s)
    {
        if (_capture is not { } from) return;
        if (DateTime.Now > _captureUntil) { _capture = null; BuildRemap(); return; }
        var pressed = Buttons.Select(b => b.Button).FirstOrDefault(b => b switch { PadButtons.L2 => s.L2 > 0.5, PadButtons.R2 => s.R2 > 0.5, _ => (s.Buttons & b) != 0 });
        if (pressed == default) { _released = true; return; }
        if (!_released) return;
        if (pressed == from) _e.Remap.Remove(from.ToString()); else _e.Remap[from.ToString()] = pressed.ToString();
        _capture = null;
        Save();
        Rebuild();
    }

    // ------------------------------------------------------------ mais ajustes

    private void BuildMore()
    {
        foreach (FrameworkElement keep in new FrameworkElement[] { _stickPreview, _stickBody, _l2, _r2, _l2Text, _r2Text, _gyroText }) UiTree.Free(keep);
        _moreBox.Children.Clear();
        _moreBox.Children.Add(PadUi.Card(StickCard()));
        _moreBox.Children.Add(PadUi.Card(TriggerCard()));
        _moreBox.Children.Add(PadUi.Card(GyroCard()));
        _moreBox.Children.Add(PadUi.Card(ButtonsCard()));
    }

    private UIElement ButtonsCard()
    {
        var st = new StackPanel();
        st.Children.Add(Head("TODOS OS BOTÕES"));
        var opts = new WrapPanel();
        opts.Children.Add(Check("Trocar os analógicos de lado", _e.SwapSticks, v => _e.SwapSticks = v));
        opts.Children.Add(Check("Botões estilo Nintendo (troca ✕/○ e □/△)", _e.NintendoLayout, v => _e.NintendoLayout = v));
        st.Children.Add(opts);
        st.Children.Add(PadParts.Tiles(6, 8, Buttons.Select(x =>
        {
            string key = x.Button.ToString();
            var box = new ComboBox { FontSize = 12 };
            box.Items.Add(new ComboBoxItem { Content = "Igual", Tag = "" });
            box.Items.Add(new ComboBoxItem { Content = "Desligado", Tag = "None" });
            foreach (var other in Buttons) if (other.Button != x.Button) box.Items.Add(new ComboBoxItem { Content = NameOf(other.Button), Tag = other.Button.ToString() });
            string current = _e.Remap.TryGetValue(key, out string? c) ? c : "";
            box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == current) ?? box.Items[0];
            box.SelectionChanged += (_, _) =>
            {
                string tag = (string)((ComboBoxItem)box.SelectedItem).Tag;
                if (tag.Length == 0) _e.Remap.Remove(key); else _e.Remap[key] = tag;
                Save();
                BuildRemap();
            };
            var cell = new StackPanel();
            cell.Children.Add(PadUi.Muted(NameOf(x.Button), 11.5));
            cell.Children.Add(box);
            return (UIElement)cell;
        }).ToList()));
        return st;
    }

    private static TextBlock Small() => new() { FontSize = 11.5, Foreground = PadUi.Res("MutedBrush"), Margin = new Thickness(0, 4, 0, 0) };
    private static TextBlock Head(string text) => new() { Text = text, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x00)), Margin = new Thickness(0, 0, 0, 8) };

    private void Save()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
        foreach (var p in new[] { _stickPreview, _leftCircle, _rightCircle }) p.Refresh();
    }

    private UIElement Slider(string label, int min, int max, int value, Action<int> set, Func<int, string>? format = null) =>
        PadUi.SliderRow(label, min, max, value, v => format?.Invoke((int)v) ?? $"{v:0}%", v => { set((int)v); Save(); }, 250);

    private CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = text, IsChecked = value, FontSize = 12.5, Margin = new Thickness(0, 0, 18, 8) };
        c.Click += (_, _) => { set(c.IsChecked == true); Save(); };
        return c;
    }

    private WrapPanel Chips<T>(IEnumerable<(T Value, string Label)> options, T current, Action<T> set) where T : struct
    {
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var list = new List<(ToggleButton B, T V)>();
        foreach (var (value, label) in options)
        {
            var b = new ToggleButton { Content = label, Style = (Style)FindResource("ChipToggle"), Margin = new Thickness(0, 0, 6, 6) };
            var v = value;
            b.Click += (_, _) => { set(v); foreach (var (o, ov) in list) o.IsChecked = EqualityComparer<T>.Default.Equals(ov, v); Save(); };
            list.Add((b, value));
            wrap.Children.Add(b);
        }
        foreach (var (b, v) in list) b.IsChecked = EqualityComparer<T>.Default.Equals(v, current);
        return wrap;
    }

    // ------------------------------------------------------------ analógicos

    private UIElement StickCard()
    {
        var st = new StackPanel();
        st.Children.Add(Head("ANALÓGICOS"));
        st.Children.Add(Chips(new[] { (false, "Esquerdo (andar)"), (true, "Direito (mira)") }, _right, v => { _right = v; BuildStick(); }));
        st.Children.Add(_stickPreview);
        st.Children.Add(_stickBody);
        BuildStick();
        return st;
    }

    private void BuildStick()
    {
        var t = _right ? _e.Right : _e.Left;
        _stickPreview.Tuning = t;
        _stickPreview.Refresh();
        _filter.Reset();
        _stickBody.Children.Clear();

        var sliders = new WrapPanel();
        sliders.Children.Add(Slider("Zona morta interna", 0, 30, t.Deadzone, v => t.Deadzone = v));
        sliders.Children.Add(Slider("Zona morta externa", 0, 30, t.OuterDeadzone, v => t.OuterDeadzone = v));
        sliders.Children.Add(Slider("Anti-zona morta", 0, 30, t.AntiDeadzone, v => t.AntiDeadzone = v));
        sliders.Children.Add(Slider("Sensibilidade", 50, 150, t.Sensitivity, v => t.Sensitivity = v));
        sliders.Children.Add(Slider("Força vertical", 50, 150, t.VerticalScale, v => t.VerticalScale = v));
        sliders.Children.Add(Slider("Suavização", 0, 100, t.Smoothing, v => t.Smoothing = v));
        _stickBody.Children.Add(sliders);

        _stickBody.Children.Add(new TextBlock { Text = "Curva de resposta", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 6) });
        var power = Slider("Curva personalizada (expoente)", 25, 300, t.CurvePower, v => t.CurvePower = v, v => (v / 100.0).ToString("0.00"));
        power.Visibility = t.Curve == StickCurve.Personalizada ? Visibility.Visible : Visibility.Collapsed;
        _stickBody.Children.Add(Chips(new[] { (StickCurve.Linear, "Linear"), (StickCurve.Suave, "Suave (mira fina)"), (StickCurve.Agressiva, "Agressiva (giro rápido)"), (StickCurve.Personalizada, "Personalizada") },
            t.Curve, c => { t.Curve = c; power.Visibility = c == StickCurve.Personalizada ? Visibility.Visible : Visibility.Collapsed; }));
        _stickBody.Children.Add(power);

        var checks = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        checks.Children.Add(Check("Zona morta por eixo (axial)", t.Axial, v => t.Axial = v));
        checks.Children.Add(Check("Anti-retorno ao soltar", t.AntiSnapback, v => { t.AntiSnapback = v; _filter.Reset(); }));
        checks.Children.Add(Check("Inverter horizontal", t.InvertX, v => t.InvertX = v));
        checks.Children.Add(Check("Inverter vertical", t.InvertY, v => t.InvertY = v));
        _stickBody.Children.Add(checks);

        _stickBody.Children.Add(PadUi.Muted(
            "Interna: ignora o começo do curso (drift). Externa: chega no máximo antes da borda (controle gasto que não alcança 100%). " +
            "Anti-zona morta: compensa a zona morta que o próprio jogo já tem. Suavização tira a tremida da mão, mas atrasa um pouco. " +
            "Anti-retorno: ao soltar de uma vez, a mola passa do centro e o personagem vira para trás por um instante; isso segura (bom em analógicos Hall Effect e TMR).", 11.5));
    }

    // ------------------------------------------------------------ gatilhos

    private UIElement TriggerCard()
    {
        var st = new StackPanel();
        st.Children.Add(Head("GATILHOS (L2 / R2)"));
        var cols = new WrapPanel();
        foreach (var (name, t, bar, text) in new[] { ("L2 (LT)", _e.L2!, _l2, _l2Text), ("R2 (RT)", _e.R2!, _r2, _r2Text) })
        {
            var col = new StackPanel { Width = 320, Margin = new Thickness(0, 0, 24, 0) };
            col.Children.Add(new TextBlock { Text = name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            col.Children.Add(bar);
            col.Children.Add(text);
            var tt = t;
            col.Children.Add(Slider("Zona morta", 0, 40, tt.Deadzone ?? _e.TriggerDeadzone, v => tt.Deadzone = v));
            col.Children.Add(Slider("Curso até 100%", 50, 100, tt.Max, v => tt.Max = v));
            col.Children.Add(Chips(new[] { (StickCurve.Linear, "Linear"), (StickCurve.Suave, "Suave"), (StickCurve.Agressiva, "Agressiva") }, tt.Curve, c => tt.Curve = c));
            col.Children.Add(Check("Gatilho sensível (qualquer toque = 100%)", tt.HairTrigger, v => tt.HairTrigger = v));
            cols.Children.Add(col);
        }
        st.Children.Add(cols);
        st.Children.Add(PadUi.Muted("Curso até 100%: o tiro sai inteiro sem apertar até o fundo. Gatilho sensível é bom para atirar em jogo de tiro; deixe desligado em corrida, onde o acelerador precisa ser dosado.", 11.5));
        return st;
    }

    // ------------------------------------------------------------ giroscópio

    private UIElement GyroCard()
    {
        var st = new StackPanel();
        st.Children.Add(Head("GIROSCÓPIO (MIRA PELO MOVIMENTO, PS4/PS5)"));
        var top = new WrapPanel();
        top.Children.Add(Check("Ligar a mira pelo giroscópio", _e.GyroAim, v => _e.GyroAim = v));
        top.Children.Add(Check("Só enquanto segura L2", _e.GyroOnlyWhenAiming, v => _e.GyroOnlyWhenAiming = v));
        top.Children.Add(Check("Inverter horizontal", _e.GyroInvertX, v => _e.GyroInvertX = v));
        top.Children.Add(Check("Inverter vertical", _e.GyroInvertY, v => _e.GyroInvertY = v));
        st.Children.Add(top);
        var sliders = new WrapPanel();
        sliders.Children.Add(Slider("Sensibilidade", 1, 100, _e.GyroSensitivity, v => _e.GyroSensitivity = v));
        sliders.Children.Add(Slider("Zona morta (mão parada)", 0, 10, _e.GyroDeadzone, v => _e.GyroDeadzone = v, v => v + " °/s"));
        sliders.Children.Add(Slider("Suavização", 0, 100, _e.GyroSmoothing, v => { _e.GyroSmoothing = v; _gyroFilter.Reset(); }));
        sliders.Children.Add(Slider("Força vertical", 50, 150, _e.GyroVertical, v => _e.GyroVertical = v));
        st.Children.Add(sliders);
        st.Children.Add(_gyroText);
        st.Children.Add(PadUi.Muted("A suavização do giroscópio só age em movimentos lentos (mira fina); virar rápido continua sem atraso.", 11.5));
        return st;
    }

    // ------------------------------------------------------------ ao vivo

    protected override void Live(PadState s)
    {
        long now = Stopwatch.GetTimestamp();
        double dt = _last == 0 ? 0.016 : Math.Min(0.1, (now - _last) / (double)Stopwatch.Frequency);
        _last = now;

        // a prévia não soma o giroscópio no analógico (ele aparece separado)
        var o = PadMapper.Map(s, _e.WithoutGyro(), _filter, dt);

        bool swap = _e.SwapSticks;
        double rawX = _right ? s.RX : s.LX, rawY = _right ? s.RY : s.LY;
        double outX = _right ^ swap ? o.RX : o.LX, outY = _right ^ swap ? o.RY : o.LY;
        _stickPreview.Show(rawX, rawY, outX, outY);

        _leftCircle.Show(s.LX, s.LY, swap ? o.RX : o.LX, swap ? o.RY : o.LY);
        _rightCircle.Show(s.RX, s.RY, swap ? o.LX : o.RX, swap ? o.LY : o.RY);
        Capture(s);
        if (_moreBox.Visibility != Visibility.Visible) return;

        double dz2 = (_e.L2!.Deadzone ?? _e.TriggerDeadzone) / 100.0, dzR = (_e.R2!.Deadzone ?? _e.TriggerDeadzone) / 100.0;
        _l2.Show(s.L2, o.L2, dz2, _e.L2.Max / 100.0);
        _r2.Show(s.R2, o.R2, dzR, _e.R2.Max / 100.0);
        _l2Text.Text = $"apertado {s.L2 * 100:0}% → jogo recebe {o.L2 * 100:0}%";
        _r2Text.Text = $"apertado {s.R2 * 100:0}% → jogo recebe {o.R2 * 100:0}%";

        var (gx, gy) = PadMapper.Gyro(s.GyroYaw, s.GyroPitch, _e, _gyroFilter, dt);
        _gyroText.Text = $"Movimento agora: {s.GyroYaw:0.0} / {s.GyroPitch:0.0} °/s → depois do filtro: {gx:0.0} / {gy:0.0} °/s";
    }
}
