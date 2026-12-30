using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.Core.Fps;
using MBExtreme.Core.Games;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Meus jogos › DLSS 5 em um jogo: mostra onde ligar dentro do jogo e compara o FPS medido neste PC com ele desligado e ligado.
/// Nada é ligado por fora: só o próprio jogo liga o DLSS 5.
/// </summary>
internal sealed class GameDlss5View : UserControl
{
    private const int Warmup = 3, Measure = 30, GiveUp = 300;
    private readonly InstalledGame _game;
    private readonly StackPanel _results = new();
    private readonly TextBlock _status = PadUi.Muted("", 13);
    private readonly Button _off, _on;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _measuringOn, _startedMonitor, _capturing;
    private DateTime _clicked;
    private DateTime? _front;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    public GameDlss5View(InstalledGame game, string gpuName, Action back, Action play)
    {
        _game = game;
        var root = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var backButton = PadUi.Button("←   Voltar");
        backButton.Margin = new Thickness(0, 0, 14, 0);
        backButton.VerticalAlignment = VerticalAlignment.Center;
        backButton.Click += (_, _) => back();
        head.Children.Add(backButton);
        var names = new StackPanel();
        names.Children.Add(new TextBlock { Text = "DLSS 5 em " + game.Name, FontSize = 22, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        names.Children.Add(PadUi.Muted("Quem liga é o próprio jogo. O MB Extreme confere o PC e mostra onde clicar.", 12.5));
        head.Children.Add(names);
        root.Children.Add(head);

        var how = new StackPanel { Margin = new Thickness(6) };
        how.Children.Add(Title("Como ligar"));
        string card = gpuName.Replace("NVIDIA ", "", StringComparison.OrdinalIgnoreCase).Replace("GeForce ", "", StringComparison.OrdinalIgnoreCase);
        how.Children.Add(Step(1, "Placa: ", card, "✓ aceita"));
        how.Children.Add(Step(2, "Driver: ", "atualizado", "✓ pronto"));
        how.Children.Add(Step(3, "", "Abra o jogo e entre nas configurações de vídeo.", ""));
        how.Children.Add(Step(4, "", $"Ligue a opção {Dlss5.OptionName}.", ""));
        var open = PadUi.Button("▶   Abrir o jogo", primary: true);
        open.FontSize = 17;
        open.Padding = new Thickness(10, 13, 10, 13);
        open.Margin = new Thickness(0, 18, 0, 0);
        open.HorizontalAlignment = HorizontalAlignment.Stretch;
        open.Click += (_, _) => play();
        how.Children.Add(open);

        var worth = new StackPanel { Margin = new Thickness(6) };
        worth.Children.Add(Title("Vale a pena no seu PC?"));
        worth.Children.Add(PadUi.Muted("Meça uma vez desligado e uma vez ligado.", 12.5));
        worth.Children.Add(_results);
        _off = PadUi.Button("Medir desligado");
        _on = PadUi.Button("Medir ligado");
        _off.Click += (_, _) => Toggle(false);
        _on.Click += (_, _) => Toggle(true);
        _on.Margin = _off.Margin = new Thickness(0);
        _status.Margin = new Thickness(0, 6, 0, 12);
        worth.Children.Add(_status);
        worth.Children.Add(PadUi.Columns((_off, 1), (_on, 1)));
        root.Children.Add(PadUi.Columns((PadUi.Card(how), 1), (PadUi.Card(worth), 1)));
        Content = root;
        _timer.Tick += (_, _) => Tick();
        Unloaded += (_, _) => Cancel("");
        ShowResults();
    }

    private static TextBlock Title(string text) => new() { Text = text, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };

    private static UIElement Step(int n, string label, string text, string ok)
    {
        var row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };
        row.Children.Add(new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = PadUi.Res("AccentBrush"), Margin = new Thickness(0, 0, 12, 0),
            Child = new TextBlock { Text = n.ToString(), FontWeight = FontWeights.Bold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        var line = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (label.Length > 0) line.Inlines.Add(new Run(label) { FontWeight = FontWeights.Bold });
        line.Inlines.Add(new Run(text + (ok.Length > 0 ? "  " : "")));
        if (ok.Length > 0) line.Inlines.Add(new Run(ok) { Foreground = PadUi.Res("OkBrush") });
        row.Children.Add(line);
        return row;
    }

    // ------------------------------------------------------------ resultado

    private void ShowResults()
    {
        _results.Children.Clear();
        var s = AppServices.GameLibrary.Get(_game.Id);
        double top = Math.Max(60, Math.Max(s.Dlss5OffFps ?? 0, s.Dlss5OnFps ?? 0) * 1.08);
        _results.Children.Add(Bar("DLSS 5 desligado", s.Dlss5OffFps, top, "OkBrush"));
        _results.Children.Add(Bar("DLSS 5 ligado", s.Dlss5OnFps, top, "AccentBrush"));
        if (Dlss5.Verdict(s.Dlss5OffFps, s.Dlss5OnFps) is { } verdict)
            _results.Children.Add(new Border
            {
                Background = PadUi.Res("Surface2Brush"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 14, 0, 4),
                Child = new TextBlock { Text = verdict, FontSize = 14, TextWrapping = TextWrapping.Wrap },
            });
    }

    private static UIElement Bar(string name, double? fps, double top, string color)
    {
        var st = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        var head = new DockPanel();
        var value = new TextBlock { Text = fps is { } v ? $"{v:0} FPS" : "não medido", FontSize = fps is null ? 13 : 21, FontWeight = FontWeights.Bold, Foreground = PadUi.Res(fps is null ? "MutedBrush" : color), VerticalAlignment = VerticalAlignment.Bottom };
        DockPanel.SetDock(value, Dock.Right);
        head.Children.Add(value);
        head.Children.Add(new TextBlock { Text = name, FontSize = 14, VerticalAlignment = VerticalAlignment.Bottom });
        st.Children.Add(head);
        double part = Math.Clamp((fps ?? 0) / top, 0, 1);
        var track = new Grid { Height = 10, Margin = new Thickness(0, 6, 0, 0) };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
        var back = new Border { Background = PadUi.Res("Surface2Brush"), CornerRadius = new CornerRadius(5) };
        Grid.SetColumnSpan(back, 2);
        track.Children.Add(back);
        track.Children.Add(new Border { Background = PadUi.Res(color), CornerRadius = new CornerRadius(5) });
        st.Children.Add(track);
        return st;
    }

    // ------------------------------------------------------------ medir

    private string? Process => _game.ExeName is { } exe ? System.IO.Path.GetFileNameWithoutExtension(exe) : null;

    private void Say(string text, string brush = "MutedBrush")
    {
        _status.Text = text;
        _status.Foreground = PadUi.Res(brush);
    }

    private void Toggle(bool on)
    {
        if (_timer.IsEnabled) { Cancel("Medição cancelada."); return; }
        if (Process is null) { Say("Abra o jogo uma vez para eu conhecer ele e tente de novo.", "WarnBrush"); return; }
        if (AppServices.GameMeasure.IsMeasuring) AppServices.GameMeasure.Stop();   // a medição automática dá lugar a esta
        _measuringOn = on;
        _clicked = DateTime.Now;
        _front = null;
        _startedMonitor = !AppServices.Overlay.IsMonitoring;
        _off.IsEnabled = !on;
        _on.IsEnabled = on;
        (on ? _on : _off).Content = "Cancelar";
        Say($"Deixe o DLSS 5 {(on ? "ligado" : "desligado")} no jogo e jogue. Meço por {Measure} segundos e toco um aviso.", "WarnBrush");
        _timer.Start();
    }

    private bool GameInFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint id);
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)id);
            return string.Equals(p.ProcessName, Process, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    /// <summary>Só conta com o jogo na frente: atrás de outra janela ele roda mais devagar e o número sairia errado.</summary>
    private void Tick()
    {
        if (!GameInFront())
        {
            if (_front is not null) Say("Você saiu do jogo. Volte para ele e eu começo de novo.", "WarnBrush");
            _front = null;
            if ((DateTime.Now - _clicked).TotalSeconds > GiveUp) Cancel("Não vi o jogo aberto. Abra o jogo e tente de novo.", "WarnBrush");
            return;
        }
        try
        {
            if (_front is null)
            {
                AppServices.Overlay.BeginCapture(Process);
                _capturing = true;
                _front = DateTime.Now;
                return;
            }
            if ((DateTime.Now - _front.Value).TotalSeconds < Warmup + Measure) return;
            var result = AppServices.Overlay.EndCapture();
            _capturing = false;
            var session = result is null ? null : FpsSessionBuilder.Build(_game.Name, null, result.PresentSeconds, Array.Empty<SensorTrack>(), Warmup, DateTime.Now, null);
            if (session is null) { Cancel("Não consegui ler o FPS deste jogo. Deixe ele sem bordas e tente de novo.", "WarnBrush"); return; }
            double fps = Math.Round(session.Metrics.AverageFps, 1);
            bool on = _measuringOn;
            AppServices.GameLibrary.Update(_game.Id, s => { if (on) s.Dlss5OnFps = fps; else s.Dlss5OffFps = fps; });
            Cancel("Medição pronta.", "OkBrush");
            System.Media.SystemSounds.Asterisk.Play();
            ShowResults();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or COMException)
        {
            Cancel("Não deu para medir. Abra o MB Extreme como administrador.", "BadBrush");
        }
    }

    private void Cancel(string text, string brush = "MutedBrush")
    {
        bool was = _timer.IsEnabled;
        _timer.Stop();
        if (_capturing) { AppServices.Overlay.EndCapture(); _capturing = false; }
        if (was && _startedMonitor && !AppServices.Overlay.OverlayVisible) AppServices.Overlay.StopMonitoring();
        _off.Content = "Medir desligado";
        _on.Content = "Medir ligado";
        _off.IsEnabled = _on.IsEnabled = true;
        Say(text, brush);
    }
}
