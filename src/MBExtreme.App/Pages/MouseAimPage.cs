using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Gamepads;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Mira do mouse em jogos de tiro: quantos centímetros de mouse dão uma volta, as três velocidades prontas, a mesma mira nos outros
/// jogos, a aceleração do Windows e a velocidade do mouse. Não mexe no jogo nem finge ser controle.
/// </summary>
internal sealed class MouseAimPage : UserControl
{
    /// <summary>Jogo na tela (em ordem alfabética), nome em <see cref="MouseAim.Games"/> e a faixa da barra de sensibilidade.</summary>
    private static readonly (string Label, string Game, double Min, double Max)[] Games =
    {
        ("Apex Legends", "Apex Legends", 0.1, 8), ("Call of Duty", "Call of Duty (2019 em diante)", 0.5, 25), ("CS2", "Counter-Strike 2", 0.1, 8),
        ("Overwatch 2", "Overwatch 2", 0.5, 25), ("Valorant", "Valorant", 0.05, 2.5),
    };
    private const string Other = "Outro";

    private readonly ContentControl _games = new(), _dpis = new(), _slider = new(), _cards = new(), _same = new(), _windows = new();
    private readonly TextBlock _hint = PadUi.Muted("", 12);
    private readonly StackPanel _hintBox = new();
    private readonly AimGauge _gauge = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _cm = new() { FontSize = 38, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _poll = PadUi.Muted("Clique e mexa o mouse por 3 segundos", 12.5);
    private readonly Button _measure;
    private readonly Core.Settings.AppSettings _s = AppServices.Settings;

    public MouseAimPage()
    {
        if (_s.AimGame != Other && Games.All(g => g.Label != _s.AimGame)) _s.AimGame = "CS2";
        if (_s.AimCm is < 1 or > 500 || double.IsNaN(_s.AimCm)) _s.AimCm = 32;

        var root = new StackPanel { Margin = new Thickness(28, 18, 28, 24) };
        root.Children.Add(PadParts.Header("Mira do mouse", PadUi.Muted("A mesma mira em todos os jogos", 13)));

        var left = new StackPanel();
        left.Children.Add(Label("Seu jogo", 0));
        left.Children.Add(_games);
        left.Children.Add(Label("DPI do mouse", 20));
        left.Children.Add(_dpis);
        _slider.Margin = new Thickness(0, 20, 0, 0);
        left.Children.Add(_slider);
        left.Children.Add(_hintBox);

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var dial = new Grid();
        dial.Children.Add(_gauge);
        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6) };
        middle.Children.Add(_cm);
        var under = PadUi.Muted("de mouse para dar uma volta", 12.5);
        under.HorizontalAlignment = HorizontalAlignment.Center;
        middle.Children.Add(under);
        dial.Children.Add(middle);
        right.Children.Add(dial);
        var ends = new DockPanel { Width = 350, Margin = new Thickness(0, 2, 0, 14) };
        var fast = PadUi.Muted("Rápida", 12.5);
        DockPanel.SetDock(fast, Dock.Right);
        ends.Children.Add(fast);
        ends.Children.Add(PadUi.Muted("Precisa", 12.5));
        right.Children.Add(ends);
        right.Children.Add(_cards);
        root.Children.Add(PadUi.Columns((PadParts.Card(left), 1), (PadParts.Card(right), 1.15)));

        var same = new StackPanel();
        var sameTitle = PadParts.Title("A mesma mira nos seus outros jogos", 14.5);
        sameTitle.Margin = new Thickness(0, 0, 0, 10);
        same.Children.Add(sameTitle);
        same.Children.Add(_same);
        root.Children.Add(PadParts.Card(same));

        _measure = PadUi.Button("Medir", primary: true);
        _measure.Click += async (_, _) => await MeasureAsync();
        root.Children.Add(PadUi.Columns((_windows, 1), (Bottom(new TextBlock { Text = "Hz", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = PadUi.Res("AccentBrush") }, "Velocidade do mouse", _poll, _measure), 1)));
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Render();
        ShowMouse();
        Loaded += (_, _) => ShowWindows();
        Unloaded += (_, _) => _s.Save();
    }

    private static TextBlock Label(string text, double top)
    {
        var t = PadParts.Title(text, 14);
        t.Margin = new Thickness(0, top, 0, 8);
        return t;
    }

    private static Border Bottom(TextBlock icon, string title, TextBlock sub, Button? action)
    {
        var row = new DockPanel();
        if (action is not null)
        {
            action.Margin = new Thickness(12, 0, 0, 0);
            action.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 14, 0);
        row.Children.Add(icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(PadParts.Title(title, 14.5));
        text.Children.Add(sub);
        row.Children.Add(text);
        return PadParts.Card(row);
    }

    private static string Fmt(double v, int decimals = 2) => v.ToString("F" + decimals, CultureInfo.GetCultureInfo("pt-BR"));
    private static AimGame Find(string name) => MouseAim.Games.First(g => g.Name == name);
    private int Dpi => _s.AimDpi > 0 ? _s.AimDpi : 800;

    /// <summary>Casas decimais úteis: jogos de número pequeno (Valorant) precisam de três.</summary>
    private static int Decimals(AimGame g) => g.Yaw > 0.05 ? 3 : 2;

    // ------------------------------------------------------------ desenho

    private void Render()
    {
        bool other = _s.AimGame == Other;
        // trocar o jogo guarda a mira (os centímetros): o que muda é o número dentro do jogo
        _games.Content = PadParts.Tiles(3, 8, Games.Select(g => g.Label).Append(Other).Select(name => (UIElement)PadParts.Option(name, _s.AimGame == name, () => { _s.AimGame = name; Render(); })).ToList());
        _dpis.Content = PadParts.Tiles(5, 8, new[] { 400, 800, 1600, 3200, 0 }.Select(d => (UIElement)PadParts.Option(d == 0 ? "Não sei" : d.ToString(), _s.AimDpi == d, () =>
        {
            // com outro DPI o número do jogo continua o mesmo, então a volta muda na mesma proporção
            if (!other) _s.AimCm *= (double)Dpi / (d > 0 ? d : 800);
            _s.AimDpi = d;
            Render();
        })).ToList());

        _hintBox.Children.Clear();
        if (other)
        {
            _slider.Content = PadUi.SliderRow("Centímetros para dar uma volta", 5, 100, Math.Clamp(_s.AimCm, 5, 100), v => $"{v:0} cm", v => { _s.AimCm = v; Numbers(); });
            _hint.Text = "No jogo, dê uma volta completa e meça com uma régua quanto o mouse andou.";
        }
        else
        {
            var row = Games.First(g => g.Label == _s.AimGame);
            var game = Find(row.Game);
            double sens = MouseAim.SensitivityFor(game.Yaw, _s.AimCm, Dpi), step = row.Max <= 3 ? 0.01 : 0.05;
            // a barra anda de um em um: cada passo vale "step" de sensibilidade. O valor exato só muda quando a barra é mexida.
            _slider.Content = PadUi.SliderRow("Sensibilidade no jogo", Math.Round(row.Min / step), Math.Round(row.Max / step), Math.Clamp(Math.Round(sens / step), Math.Round(row.Min / step), Math.Round(row.Max / step)),
                v => Fmt(v * step), v => { _s.AimCm = MouseAim.CmPer360(game.Yaw, v * step, Dpi); Numbers(); });
            _hint.Text = (_s.AimDpi == 0 ? "Sem o DPI usamos 800, o mais comum. " : "") + "Onde fica: " + game.Hint;
        }
        UiTree.Free(_hint);
        _hint.Margin = new Thickness(0, 6, 0, 0);
        _hintBox.Children.Add(_hint);
        if (_s.AimGame == "Call of Duty")
        {
            var link = PadUi.Muted("Outros ajustes no Call of Duty.", 12);
            link.Margin = new Thickness(0, 4, 0, 0);
            _hintBox.Children.Add(link);
            _hintBox.Children.Add(SaibaMais.Attach(link, string.Join("\n", MouseAim.CodTips.Select(t => "• " + t)), new Thickness(0, 6, 0, 0)));
        }
        Numbers();
    }

    /// <summary>O que muda enquanto a barra anda (sem remontar a barra).</summary>
    private void Numbers()
    {
        bool other = _s.AimGame == Other;
        _gauge.Show(_s.AimCm);
        _cm.Text = Fmt(_s.AimCm, 1) + " cm";
        var game = other ? null : Find(Games.First(g => g.Label == _s.AimGame).Game);
        string[] names = { "Precisa", "Equilibrada", "Rápida" };
        int nearest = Enumerable.Range(0, 3).MinBy(i => Math.Abs(Math.Log(MouseAim.Styles[i].CmPer360 / _s.AimCm)));
        _cards.Content = PadParts.Tiles(3, 10, Enumerable.Range(0, 3).Select(i =>
        {
            var style = MouseAim.Styles[i];
            string value = game is null ? $"{style.CmPer360:0} cm" : Fmt(MouseAim.SensitivityFor(game.Yaw, style.CmPer360, Dpi), Decimals(game));
            var st = new StackPanel();
            st.Children.Add(Center(names[i], 13.5, "TextBrush"));
            st.Children.Add(Center(value, 21, "AccentBrush"));
            var copy = CopyButton(value);
            copy.HorizontalAlignment = HorizontalAlignment.Center;
            copy.Margin = new Thickness(0, 6, 0, 0);
            st.Children.Add(copy);
            bool on = i == nearest;
            return (UIElement)new Border
            {
                Background = on ? new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xC4, 0x00)) : PadUi.Res("Surface2Brush"), BorderBrush = PadUi.Res(on ? "AccentBrush" : "BorderBrush"), BorderThickness = new Thickness(on ? 2 : 1),
                CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 10, 10, 12), Child = st, ToolTip = $"{style.CmPer360:0} cm por volta. {style.Hint}",
            };
        }).ToList());

        var rest = Games.Where(g => g.Label != _s.AimGame).ToList();
        _same.Content = PadParts.Tiles(rest.Count, 10, rest.Select(g =>
        {
            var to = Find(g.Game);
            string value = Fmt(MouseAim.SensitivityFor(to.Yaw, _s.AimCm, Dpi), Decimals(to));
            var row = new DockPanel();
            var copy = CopyButton(value);
            copy.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(copy, Dock.Right);
            row.Children.Add(copy);
            var st = new StackPanel();
            st.Children.Add(PadUi.Muted(g.Label, 12));
            st.Children.Add(new TextBlock { Text = value, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = PadUi.Res("AccentBrush") });
            row.Children.Add(st);
            return (UIElement)new Border { Background = PadUi.Res("Surface2Brush"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9), Child = row, ToolTip = to.Hint };
        }).ToList());
    }

    private static TextBlock Center(string text, double size, string brush) => new() { Text = text, FontSize = size, FontWeight = FontWeights.Bold, Foreground = PadUi.Res(brush), HorizontalAlignment = HorizontalAlignment.Center };

    private static Button CopyButton(string value)
    {
        Button? b = null;
        b = PadParts.Small("Copiar", () => b!.Content = PadParts.Copy(value.Replace(',', '.')) ? "Copiado" : "Tente de novo");
        return b;
    }

    // ------------------------------------------------------------ Windows e mouse

    private void ShowWindows(string? error = null)
    {
        var tweak = AppServices.Tweaks.FirstOrDefault(t => t.Id == "periph-mouse-accel");
        if (tweak is null) return;
        bool off = tweak.IsApplied() == true;
        var sub = PadUi.Muted(error ?? (off ? "Desligada: a mira fica sempre igual" : "Ligada: atrapalha a mira"), 12.5);
        sub.Foreground = PadUi.Res(error is not null ? "BadBrush" : off ? "OkBrush" : "WarnBrush");
        var button = PadUi.Button(off ? "Desfazer" : "Desligar", primary: !off);
        button.Click += (_, _) =>
        {
            var outcome = Core.Tweaks.TweakRunner.Run(new[] { new Core.Tweaks.TweakWork(tweak, !off) }).Single();
            ShowWindows(outcome.Success ? null : "Não deu para mudar: " + outcome.Error);
        };
        // já veio desligada de fora do programa: não há o que desfazer
        if (off && !tweak.HasBackup) button.Visibility = Visibility.Collapsed;
        _windows.Content = Bottom(new TextBlock { Text = "\uE962", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 28, Foreground = PadUi.Res("AccentBrush") }, "Aceleração do Windows", sub, button);
    }

    private void ShowMouse()
    {
        if (_s.MouseResponseMs is not { } ms || ms <= 0) return;
        double hz = 1000 / ms;
        _poll.Text = $"{hz:0} Hz: " + (hz >= 999 ? "ótimo" : hz >= 499 ? "bom, mas dá para subir no programa do mouse" : "baixo, suba para 1000 no programa do mouse");
        _poll.Foreground = PadUi.Res(hz >= 999 ? "OkBrush" : "WarnBrush");
    }

    private async Task MeasureAsync()
    {
        _measure.IsEnabled = false;
        try
        {
            _poll.Foreground = PadUi.Res("WarnBrush");
            var times = await RawInputMeter.CaptureAsync(RawInputMeter.Mouse, 3, s => _poll.Text = $"Mexa em círculos rápidos... {s}");
            if (times is null) { _poll.Text = "O Windows não deixou ler o mouse. Desligue o Teclado e mouse e tente de novo."; return; }
            if (MouseAim.PollingRate(times) is not { } rate) { _poll.Text = "Chegou pouco movimento. Clique e mexa sem parar."; return; }
            _s.MouseResponseMs = Math.Round(1000.0 / rate.Hz, 3);
            _s.Save();
            ShowMouse();
        }
        finally { _measure.IsEnabled = true; }
    }
}
