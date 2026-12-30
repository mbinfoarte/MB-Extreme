using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using MBExtreme.Core.Gamepads;

namespace MBExtreme.UI.Pages;

/// <summary>Controle · Teclado e mouse viram controle: escolher o controle, ligar, a mira do mouse e as teclas de cada botão.</summary>
internal sealed class MbKbmPage : MbControlPageBase
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);

    /// <summary>As teclas que aparecem de cara: ação, nome no PS4, nome no Xbox e o que faz no jogo.</summary>
    private static readonly (string Id, string Ps, string Xbox, string Does)[] Main =
    {
        ("R2", "R2", "RT", "atirar"), ("L2", "L2", "LT", "mirar"), ("Cross", "✕", "A", "pular"), ("Square", "□", "X", "recarregar"), ("L3", "L3", "LS", "correr"), ("Triangle", "△", "Y", "trocar arma"),
    };

    private readonly KbmSettings _s = AppServices.Settings.Kbm;
    private readonly ContentControl _targets = new(), _games = new(), _aims = new(), _sens = new();
    private readonly Button _toggle = PadUi.Button("Ligar", primary: true), _more = PadUi.Button("Mais ajustes da mira"), _all;
    private readonly TextBlock _status = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
    private readonly StackPanel _moreBox = new() { Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed };
    private readonly ContentControl _keys = new();
    private readonly Ellipse _dot = new() { Width = 14, Height = 14, Fill = new SolidColorBrush(PadParts.Yellow) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private bool _allKeys, _capturing;

    public MbKbmPage()
    {
        _save.Tick += (_, _) => { _save.Stop(); AppServices.Settings.Save(); };
        var warn = PadParts.Pill("! Não use em jogos online com mira assistida", "WarnBrush");
        warn.ToolTip = "Em jogos como Call of Duty e Fortnite, usar mouse como controle pode ser visto como trapaça e banir a conta.";
        Body.Children.Add(PadParts.Header("Teclado e mouse viram controle", warn));

        // o que você usa → o que o jogo vê → ligar
        var flow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var use = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var icons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        icons.Children.Add(Glyph("\uE765", 46));
        icons.Children.Add(Glyph("\uE962", 40));
        use.Children.Add(icons);
        var you = PadUi.Muted("Você usa", 12.5);
        you.HorizontalAlignment = HorizontalAlignment.Center;
        use.Children.Add(you);
        flow.Children.Add(use);
        flow.Children.Add(Glyph("\uE72A", 28));
        _targets.Width = 290;
        _targets.Margin = new Thickness(10, 0, 26, 0);
        flow.Children.Add(_targets);
        var go = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 210 };
        _toggle.FontSize = 19;
        _toggle.Padding = new Thickness(14, 12, 14, 12);
        _toggle.Margin = new Thickness(0);
        _toggle.Click += (_, _) => { if (AppServices.Kbm.Running) AppServices.Kbm.Stop(); else AppServices.Kbm.Start(); ShowState(); };
        go.Children.Add(_toggle);
        var pause = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        pause.Children.Add(Cap(_s.ToggleKey));
        var pauseText = PadUi.Muted("pausa e volta", 12.5);
        pauseText.VerticalAlignment = VerticalAlignment.Center;
        pause.Children.Add(pauseText);
        go.Children.Add(pause);
        flow.Children.Add(go);
        var top = new StackPanel();
        top.Children.Add(flow);
        top.Children.Add(_status);
        Body.Children.Add(PadParts.Card(top));

        // jogo e mira
        var left = new StackPanel();
        left.Children.Add(Label("Jogo", 0));
        left.Children.Add(_games);
        left.Children.Add(Label("Mira", 20));
        left.Children.Add(_aims);
        _sens.Margin = new Thickness(0, 20, 0, 10);
        left.Children.Add(_sens);
        var foot = new DockPanel();
        var circle = new Canvas { Width = 104, Height = 104 };
        circle.Children.Add(new Ellipse { Width = 104, Height = 104, Stroke = PadUi.Res("BorderBrush"), StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0C)) });
        circle.Children.Add(_dot);
        circle.ToolTip = "A mira ao vivo, com o controle ligado";
        DockPanel.SetDock(circle, Dock.Right);
        foot.Children.Add(circle);
        _more.HorizontalAlignment = HorizontalAlignment.Left;
        _more.VerticalAlignment = VerticalAlignment.Center;
        _more.Click += (_, _) =>
        {
            bool open = _moreBox.Visibility != Visibility.Visible;
            _moreBox.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            _more.Content = open ? "Mostrar menos" : "Mais ajustes da mira";
        };
        foot.Children.Add(_more);
        left.Children.Add(foot);
        left.Children.Add(_moreBox);

        // teclas
        var right = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        _all = PadParts.Small("Ver todas", () => { _allKeys = !_allKeys; BuildKeys(); });
        var reset = PadParts.Small("Voltar ao padrão", () =>
        {
            _s.Bindings = KbmPresets.CallOfDuty.IsChosen(_s)
                ? new Dictionary<string, string>(KbmPresets.CallOfDuty.Bindings, StringComparer.OrdinalIgnoreCase) : KbmMapper.DefaultBindings();
            Save();
            Refresh();
        });
        reset.Margin = new Thickness(8, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(_all);
        buttons.Children.Add(reset);
        DockPanel.SetDock(buttons, Dock.Right);
        head.Children.Add(buttons);
        head.Children.Add(PadParts.Title("Teclas"));
        right.Children.Add(head);
        right.Children.Add(_keys);
        Body.Children.Add(PadUi.Columns((PadParts.Card(left), 1), (PadParts.Card(right), 1.25)));

        Action changed = () => Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded && !_capturing) Refresh(); }));
        Loaded += (_, _) => { AppServices.Kbm.Changed += changed; Refresh(); };
        Unloaded += (_, _) => AppServices.Kbm.Changed -= changed;
        Refresh();
    }

    private static TextBlock Glyph(string glyph, double size) => new()
    {
        Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Foreground = new SolidColorBrush(PadParts.Yellow), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0),
    };

    private static TextBlock Label(string text, double top)
    {
        var t = PadParts.Title(text, 14);
        t.Margin = new Thickness(0, top, 0, 8);
        return t;
    }

    private static Border Cap(string text) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2B)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x54)), BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(7),
        Padding = new Thickness(9, 4, 9, 4), MinWidth = 32, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center },
    };

    protected override void Live(PadState s)
    {
        var st = AppServices.Kbm.Last;
        Canvas.SetLeft(_dot, 52 + st.RX * 43 - 7);
        Canvas.SetTop(_dot, 52 + st.RY * 43 - 7);
    }

    private void Save() { _save.Stop(); _save.Start(); }

    // ------------------------------------------------------------ desenho

    private void Refresh()
    {
        _targets.Content = PadParts.Tiles(2, 12, new[] { (VirtualTarget.DualShock4, "PS4"), (VirtualTarget.Xbox360, "Xbox 360") }.Select(t => (UIElement)PadParts.Pick("\uE7FC", t.Item2, "", _s.Target == t.Item1, () =>
        {
            _s.Target = t.Item1;
            Save();
            if (AppServices.Kbm.Running) AppServices.Kbm.Start();
            Refresh();
        })).ToList());
        var cod = KbmPresets.CallOfDuty;
        bool isCod = cod.IsChosen(_s);
        _games.Content = PadParts.Tiles(2, 8, new UIElement[]
        {
            PadParts.Option(cod.Name, isCod, () => Apply(cod.ApplyTo)),
            PadParts.Option("Outros jogos", !isCod, () => { if (KbmPresets.CallOfDuty.IsChosen(_s)) Apply(ToDefault); }),
        });
        ShowAims();
        _sens.Content = Slider("Sensibilidade", 1, 100, _s.Sensitivity, v => _s.Sensitivity = v);
        FillMore(isCod);
        BuildKeys();
        ShowState();
    }

    private void ShowAims() => _aims.Content = PadParts.Tiles(3, 8, new[] { (StickCurve.Suave, "Precisa"), (StickCurve.Linear, "Equilibrada"), (StickCurve.Agressiva, "Giro rápido") }
        .Select(c => (UIElement)PadParts.Option(c.Item2, _s.Curve == c.Item1, () => { _s.Curve = c.Item1; Save(); Refresh(); })).ToList());

    private static void ToDefault(KbmSettings s)
    {
        var fresh = new KbmSettings();
        s.Preset = "";
        (s.Target, s.Sensitivity, s.Acceleration, s.AntiDeadzone, s.Smoothing, s.Curve, s.Bindings) = (fresh.Target, fresh.Sensitivity, fresh.Acceleration, fresh.AntiDeadzone, fresh.Smoothing, fresh.Curve, fresh.Bindings);
    }

    private void Apply(Action<KbmSettings> change)
    {
        var old = _s.Target;
        change(_s);
        AppServices.Settings.Save();
        if (AppServices.Kbm.Running && old != _s.Target) AppServices.Kbm.Start();
        Refresh();
    }

    private Border Slider(string label, int min, int max, int value, Action<int> set) =>
        PadUi.SliderRow(label, min, max, value, v => $"{v:0}%", v => { set((int)v); Save(); });

    private void FillMore(bool cod)
    {
        _moreBox.Children.Clear();
        _moreBox.Children.Add(Slider("Aceleração", 0, 100, _s.Acceleration, v => _s.Acceleration = v));
        _moreBox.Children.Add(Slider("Anti-zona morta do jogo", 0, 40, _s.AntiDeadzone, v => _s.AntiDeadzone = v));
        _moreBox.Children.Add(Slider("Suavização", 0, 90, _s.Smoothing, v => _s.Smoothing = v));
        _moreBox.Children.Add(PadUi.Muted("A mira anda sozinha? Diminua a anti-zona morta. Demora para mexer? Aumente.", 12));
        if (!cod) return;
        var title = PadParts.Title("Ajuste também dentro do jogo", 13);
        title.Margin = new Thickness(0, 12, 0, 4);
        _moreBox.Children.Add(title);
        foreach (string tip in KbmPresets.CallOfDuty.InGameTips) _moreBox.Children.Add(PadUi.Muted("• " + tip, 12));
        _moreBox.Children.Add(PadUi.Muted("Só para a campanha dos Call of Duty antigos. Nos novos (2019 em diante) e no Battlefield 6 o anti-cheat não aceita: o MB desliga sozinho quando eles abrem.", 12));
    }

    private void ShowState()
    {
        bool on = AppServices.Kbm.Running;
        _toggle.Content = on ? "Desligar" : "Ligar";
        _status.Text = AppServices.Kbm.Status;
        _status.Visibility = !on && AppServices.Kbm.Status.StartsWith("Desligado", StringComparison.Ordinal) ? Visibility.Collapsed : Visibility.Visible;
        _status.Foreground = PadUi.Res(on && !AppServices.Kbm.Paused ? "OkBrush" : "WarnBrush");
    }

    // ------------------------------------------------------------ teclas

    private void BuildKeys()
    {
        bool xbox = _s.Target == VirtualTarget.Xbox360;
        _all.Content = _allKeys ? "Ver só as principais" : "Ver todas";
        var rows = _allKeys
            ? KbmMapper.Actions.Select(a => KeyRow(a.Id, a.Name)).ToList()
            : Main.Select(m => KeyRow(m.Id, $"{(xbox ? m.Xbox : m.Ps)} · {m.Does}")).ToList();
        _keys.Content = PadParts.Tiles(_allKeys ? 2 : 1, 8, rows);
    }

    private UIElement KeyRow(string action, string name)
    {
        var keys = _s.Bindings.Where(b => b.Value == action).Select(b => KbmMapper.KeyLabel(b.Key)).ToList();
        var cap = Cap(keys.Count == 0 ? "—" : _allKeys ? string.Join(" ou ", keys) : keys[0]);
        var line = new DockPanel();
        var change = PadParts.Small("Trocar", () => _ = ChangeKeyAsync(action, (TextBlock)cap.Child));
        change.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(change, Dock.Right);
        line.Children.Add(change);
        line.Children.Add(cap);
        line.Children.Add(new TextBlock { Text = "→", FontSize = 16, Foreground = new SolidColorBrush(PadParts.Yellow), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        line.Children.Add(new TextBlock { Text = name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return new Border { Background = PadUi.Res("Surface2Brush"), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 8, 10, 8), Child = line };
    }

    private async Task ChangeKeyAsync(string action, TextBlock cap)
    {
        if (_capturing) return;
        _capturing = true;
        try
        {
            cap.Text = "aperte a tecla...";
            if (await CaptureKeyAsync() is { } pressed)
            {
                foreach (string k in _s.Bindings.Where(b => b.Value == action || b.Key.Equals(pressed, StringComparison.OrdinalIgnoreCase)).Select(b => b.Key).ToList()) _s.Bindings.Remove(k);
                _s.Bindings[pressed] = action;
                Save();
            }
        }
        finally { _capturing = false; }
        Refresh();
    }

    /// <summary>Espera a próxima tecla ou botão do mouse (até 6 s). O clique que abriu a captura é ignorado.</summary>
    private static async Task<string?> CaptureKeyAsync()
    {
        await Task.Delay(250);
        while ((GetAsyncKeyState(0x01) & 0x8000) != 0) await Task.Delay(15);
        var until = DateTime.Now.AddSeconds(6);
        while (DateTime.Now < until)
        {
            foreach (var (name, vk) in KbmMapper.Keys)
                if ((GetAsyncKeyState(vk) & 0x8000) != 0) return name;
            await Task.Delay(15);
        }
        return null;
    }
}
