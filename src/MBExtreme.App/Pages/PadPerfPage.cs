using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Gamepads;
using MBExtreme.Core.Hardware;
using MBExtreme.Core.Operations;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Controle · Desempenho e latência: escolha onde aplicar (controle, mouse, teclado, placa de vídeo, USB), o nível, e aplique.
/// O que está ligado no PC já vem marcado. Os números são só os medidos aqui; cada ajuste tem volta na Central Desfazer.
/// </summary>
internal sealed class PadPerfPage : UserControl
{
    private readonly ContentControl _targets = new(), _ports = new(), _levels = new(), _results = new();
    private readonly TextBlock _status = PadUi.Muted("", 13);
    private readonly TextBlock _best = PadUi.Muted("Clique em uma porta para marcar o que está nela", 12.5);
    private readonly Button _measure = PadUi.Button("Medir"), _undo = PadUi.Button("Desfazer"), _apply = PadUi.Button("Aplicar", primary: true);
    private IReadOnlyList<UsbPortInfo> _found = Array.Empty<UsbPortInfo>();
    private IReadOnlyList<MeasurablePad> _pads = Array.Empty<MeasurablePad>();
    private PerfTarget _on;
    private CompetitiveLevel _level = AppServices.Settings.PadCompetitiveLevel ?? CompetitiveLevel.Avancado;
    private bool _read, _busy, _touched;
    private CancellationTokenSource? _cts;

    public PadPerfPage()
    {
        Focusable = true;   // na medição do teclado as letras caem aqui, não num botão
        FocusVisualStyle = null;
        var root = new StackPanel { Margin = new Thickness(28, 18, 28, 24) };
        _measure.Click += async (_, _) => await MeasureAsync();
        _undo.Click += async (_, _) => await UndoAsync();
        root.Children.Add(PadParts.Header("Desempenho e latência", null, _measure, _undo));
        _status.Margin = new Thickness(0, 0, 0, 12);
        _status.Visibility = Visibility.Collapsed;
        root.Children.Add(_status);
        root.Children.Add(Step("1", "Onde aplicar"));
        root.Children.Add(_targets);

        var ports = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var again = PadParts.Small("Ler de novo", () => _ = ReadAsync());
        DockPanel.SetDock(again, Dock.Right);
        head.Children.Add(again);
        head.Children.Add(PadParts.Title("Portas da sua placa-mãe"));
        _best.Margin = new Thickness(12, 0, 0, 0);
        _best.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(_best);
        ports.Children.Add(head);
        ports.Children.Add(_ports);
        var card = PadParts.Card(ports);
        card.Margin = new Thickness(0, 14, 0, 14);
        root.Children.Add(card);

        root.Children.Add(Step("2", "Nível"));
        root.Children.Add(_levels);
        _results.Margin = new Thickness(0, 14, 0, 0);
        root.Children.Add(_results);
        _apply.FontSize = 19;
        _apply.Margin = new Thickness(0);
        _apply.Click += async (_, _) => await ApplyAsync();
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        Render();
        Loaded += (_, _) => { if (!_read) _ = ReadAsync(); };
        Unloaded += (_, _) => _cts?.Cancel();
    }

    private static UIElement Step(string number, string text)
    {
        var line = PadParts.Title("", 15.5);
        line.Inlines.Add(new System.Windows.Documents.Run(number + "   ") { Foreground = PadUi.Res("AccentBrush") });
        line.Inlines.Add(new System.Windows.Documents.Run(text));
        line.Margin = new Thickness(0, 0, 0, 10);
        return line;
    }

    private void Say(string text, string brush = "MutedBrush")
    {
        _status.Text = text;
        _status.Foreground = PadUi.Res(brush);
        _status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ------------------------------------------------------------ leitura do PC

    private async Task ReadAsync()
    {
        _read = true;
        _found = await Task.Run(() =>
        {
            try { return WinUsbTopology.Read(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException or IOException) { return Array.Empty<UsbPortInfo>(); }
        });
        _pads = await Task.Run(() => MeasurablePad.Find());
        await AppServices.Games.ReadHardwareAsync();
        if (!_touched)
        {
            _on = PerfTarget.None;
            if (Port(UsbUse.Controller) is not null || _pads.Count > 0) _on |= PerfTarget.Pad;
            if (Port(UsbUse.Mouse) is not null) _on |= PerfTarget.Mouse;
            if (Port(UsbUse.Keyboard) is not null) _on |= PerfTarget.Keyboard;
            if (AppServices.Games.Gpu is not null) _on |= PerfTarget.Gpu;
        }
        var advice = _found.Count == 0 ? null : UsbPorts.Recommend(_found).FirstOrDefault(a => a.For == UsbUse.Controller);
        _best.Text = _found.Count == 0 ? "Não deu para ler. Abra o programa como administrador."
            : "Clique em uma porta para marcar o que está nela" + (advice?.Port is { } p ? $" · melhor para o controle: {p.Name}" : "");
        Render();
    }

    private UsbPortInfo? Port(UsbUse use) => _found.FirstOrDefault(p => p.Use == use);

    // ------------------------------------------------------------ desenho

    private void Render()
    {
        string Where(UsbUse use) => Port(use)?.Name ?? (_read ? "Não encontrado" : "Procurando...");
        string gpu = (AppServices.Games.Gpu?.Name ?? "").Replace("NVIDIA ", "").Replace("AMD ", "").Replace("Intel(R) ", "");
        _targets.Content = PadParts.Tiles(5, 12, new UIElement[]
        {
            Tile(PerfTarget.Pad, "\uE7FC", "Controle", Port(UsbUse.Controller)?.Name ?? (_pads.Count > 0 ? _pads[0].Link == PadLink.Bluetooth ? "Bluetooth" : "Cabo USB" : Where(UsbUse.Controller))),
            Tile(PerfTarget.Mouse, "\uE962", "Mouse", Where(UsbUse.Mouse)),
            Tile(PerfTarget.Keyboard, "\uE765", "Teclado", Where(UsbUse.Keyboard)),
            Tile(PerfTarget.Gpu, "\uE950", "Placa de vídeo", gpu.Length > 0 ? gpu : _read ? "Não encontrada" : "Procurando..."),
            Tile(PerfTarget.Usb, "\uE88E", "Todas as portas USB", _found.Count > 0 ? $"{_found.Count} portas" : ""),
        });
        _ports.Content = PadParts.Tiles(10, 8, _found.Select(PortTile).ToList());
        _levels.Content = PadParts.Tiles(3, 12, new UIElement[]
        {
            LevelTile(CompetitiveLevel.Basico, "Básico", "100% seguro"),
            LevelTile(CompetitiveLevel.Avancado, "Avançado", "Recomendado"),
            LevelTile(CompetitiveLevel.Extreme, "Extreme", "Máximo, com 1000 Hz no controle"),
        });
        RenderResults();
    }

    private Border Tile(PerfTarget target, string glyph, string name, string sub) =>
        PadParts.Pick(glyph, name, sub, _on.HasFlag(target), () => Toggle(target));

    private void Toggle(PerfTarget target)
    {
        if (_busy || target == PerfTarget.None) return;
        _touched = true;
        _on ^= target;
        // "Todas as portas" leva junto o que está ligado nelas
        if (target == PerfTarget.Usb && _on.HasFlag(PerfTarget.Usb)) _on |= PerfTarget.Pad | PerfTarget.Mouse | PerfTarget.Keyboard;
        Render();
    }

    private Border LevelTile(CompetitiveLevel level, string name, string sub)
    {
        bool applied = AppServices.Settings.PadCompetitiveLevel == level;
        var tile = PadParts.Pick(null, name, applied ? sub + " · aplicado" : sub, _level == level, () => { if (_busy) return; _level = level; Render(); });
        tile.ToolTip = level switch
        {
            CompetitiveLevel.Basico => "O Windows não põe mais o que você marcou para dormir.",
            CompetitiveLevel.Avancado => "Tudo do Básico, prioridade para jogos no Windows e leitura direta do controle. Se houver dois Bluetooth, desliga o interno.",
            _ => "Tudo do Avançado, modo MSI no USB e na placa de vídeo e leitura do controle a cada 1 ms. Crie um ponto de restauração antes.",
        };
        return tile;
    }

    private Border PortTile(UsbPortInfo p)
    {
        var target = PerfPlan.TargetOf(p.Use);
        bool on = target != PerfTarget.None && _on.HasFlag(target);
        var color = p.Kind switch { UsbPortKind.Usb2 => Color.FromRgb(0x3A, 0x3A, 0x42), UsbPortKind.Usb3 => Color.FromRgb(0x2F, 0x6B, 0xFF), _ => Color.FromRgb(0xE5, 0x48, 0x4D) };
        var st = new StackPanel();
        st.Children.Add(new Border { Width = p.TypeC ? 26 : 34, Height = p.TypeC ? 9 : 14, CornerRadius = new CornerRadius(p.TypeC ? 5 : 3), Background = new SolidColorBrush(color), BorderBrush = new SolidColorBrush(Color.FromRgb(0xC9, 0xCB, 0xD1)), BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 2, 0, 6) });
        st.Children.Add(new TextBlock { Text = p.Name, FontSize = 11.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        st.Children.Add(new TextBlock { Text = p.Use switch { UsbUse.None => "Vazia", UsbUse.Other => p.Device ?? "", _ => Short(p.Use) }, FontSize = 11, Foreground = PadUi.Res("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var tile = new Border
        {
            Background = on ? new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xC4, 0x00)) : PadUi.Res("Surface2Brush"), BorderBrush = on ? PadUi.Res("AccentBrush") : PadUi.Res("BorderBrush"), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(4, 7, 4, 7), Child = st,
            ToolTip = $"{p.Name}\n{p.KindText}\nVem de: {p.SourceText}" + (p.BehindHub ? "\nPassa por um hub: evite para o controle." : "") + (p.Device is null ? "" : $"\nLigado: {p.Device}")
                + (target == PerfTarget.Usb ? "\nEntra com \"Todas as portas USB\"." : ""),
        };
        if (target != PerfTarget.None) tile.Cursor = System.Windows.Input.Cursors.Hand;
        tile.MouseLeftButtonUp += (_, _) => Toggle(target);
        return tile;
    }

    private static string Short(UsbUse use) => use switch
    {
        UsbUse.Controller => "Controle", UsbUse.BluetoothAdapter => "Bluetooth", UsbUse.Mouse => "Mouse", UsbUse.Keyboard => "Teclado", UsbUse.CaptureCard => "Captura",
        UsbUse.Webcam => "Webcam", UsbUse.Audio => "Áudio", UsbUse.Storage => "Disco", UsbUse.Hub => "Hub", _ => UsbPorts.UseText(use),
    };

    // ------------------------------------------------------------ resultado

    private double? PadMs()
    {
        var pad = _pads.FirstOrDefault();
        return pad is not null && AppServices.Settings.PadMeasurements.TryGetValue(PadLatencyReport.RecordKey(pad.Product, pad.Link), out var r) ? PadLatencyReport.FromRecord(pad.Link, r).AverageMs : null;
    }

    private void RenderResults()
    {
        int n = System.Numerics.BitOperations.PopCount((uint)_on);
        _apply.Content = _busy ? "Aguarde..." : n == 0 ? "Escolha onde aplicar" : n == 1 ? "Aplicar" : $"Aplicar nos {n}";
        _apply.IsEnabled = !_busy && n > 0;
        _measure.IsEnabled = _undo.IsEnabled = !_busy;
        double? pad = PadMs();
        bool canOverclock = _pads.FirstOrDefault() is { Link: PadLink.Usb } p && PadOverclock.IsSupported(p.Vendor, p.Product);
        UiTree.Free(_apply);
        _results.Content = PadUi.Columns(
            (Result("Controle", pad, "", pad is { } v && v > 2.1 ? canOverclock ? "dá para melhorar" : "no limite do controle" : null, canOverclock && pad is > 2.1 ? "Ativar 1000 Hz" : "Cabo ou Bluetooth?", canOverclock && pad is > 2.1 ? "pad-overclock" : "pad-analyzer"), 1),
            (Result("Mouse", AppServices.Settings.MouseResponseMs, "", "suba no programa do mouse", null, null), 1),
            (Result("Teclado", AppServices.Settings.KeyboardResponseMs, "até ", "é o normal deste teclado", null, null), 1),
            (_apply, 1.2));
        _apply.VerticalAlignment = VerticalAlignment.Stretch;
    }

    private static Border Result(string name, double? ms, string prefix, string? slow, string? link, string? page)
    {
        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        string brush = ms is not { } v ? "MutedBrush" : PerfPlan.Grade(v) switch { 0 => "OkBrush", _ => "WarnBrush" };
        void Add(string text, double size, string color, bool bold = false) => st.Children.Add(new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = PadUi.Res(color), HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Add(name, 13, "MutedBrush");
        Add(ms is { } m ? $"{prefix}{m:0.0} ms" : "—", 30, brush, true);
        Add(ms is not { } x ? "clique em Medir" : PerfPlan.Grade(x) == 0 ? "já está ótimo" : slow ?? "", 12.5, "MutedBrush");
        if (link is not null && page is not null)
        {
            var b = PadParts.Small(link, () => MainWindow.Current?.Go(page));
            b.Margin = new Thickness(0, 8, 0, 0);
            b.HorizontalAlignment = HorizontalAlignment.Center;
            st.Children.Add(b);
        }
        var card = PadParts.Card(st);
        card.Margin = new Thickness(0);
        card.MinHeight = 126;
        return card;
    }

    // ------------------------------------------------------------ medir, aplicar e desfazer

    private async Task MeasureAsync()
    {
        if (_busy) return;
        _busy = true;
        RenderResults();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var missing = new List<string>();
        try
        {
            _pads = await Task.Run(() => MeasurablePad.Find(), token);
            if (_pads.FirstOrDefault() is { } pad && _on.HasFlag(PerfTarget.Pad))
            {
                Say("Controle: mexa o analógico em círculos sem parar por 5 segundos...", "WarnBrush");
                var report = await Task.Run(() => pad.Measure(5000, token), token);
                if (report is null) missing.Add("controle");
                else AppServices.Settings.PadMeasurements[PadLatencyReport.RecordKey(pad.Product, pad.Link)] = report.ToRecord(DateTime.Now);
                RenderResults();
            }
            if (_on.HasFlag(PerfTarget.Mouse))
            {
                token.ThrowIfCancellationRequested();
                var times = await RawInputMeter.CaptureAsync(RawInputMeter.Mouse, 3, s => Say($"Mouse: mexa em círculos rápidos... {s}", "WarnBrush"));
                if (times is not null && MouseAim.PollingRate(times) is { } rate) AppServices.Settings.MouseResponseMs = Math.Round(1000.0 / rate.Hz, 3);
                else missing.Add("mouse");
                RenderResults();
            }
            if (_on.HasFlag(PerfTarget.Keyboard))
            {
                token.ThrowIfCancellationRequested();
                Focus();
                var times = await RawInputMeter.CaptureAsync(RawInputMeter.Keyboard, 5, s => Say($"Teclado: passe a mão por várias letras, bem rápido... {s}", "WarnBrush"));
                if (times is not null && PerfPlan.KeyboardMs(times) is { } ms) AppServices.Settings.KeyboardResponseMs = ms;
                else missing.Add("teclado");
            }
            AppServices.Settings.Save();
            if (missing.Count > 0) Say("Chegou pouco movimento de: " + string.Join(", ", missing) + ". Clique em Medir e tente de novo.", "WarnBrush");
            else Say(_on == PerfTarget.None || _on == PerfTarget.Gpu ? "Marque o controle, o mouse ou o teclado para medir." : "Medição pronta.", "OkBrush");
        }
        catch (OperationCanceledException) { Say(""); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException) { Say("Não deu para medir: " + ex.Message, "BadBrush"); }
        finally
        {
            _busy = false;
            RenderResults();
        }
    }

    private async Task ApplyAsync()
    {
        if (_busy || _on == PerfTarget.None) return;
        var ids = PerfPlan.TweakIds(_on, _level);
        if (_level == CompetitiveLevel.Extreme
            && MessageBox.Show("O Extreme mexe no jeito que o USB e a placa de vídeo falam com o processador. Se algo parar de funcionar, desfaça pela Central Desfazer (no Modo de Segurança, se preciso).\n\nCrie um ponto de restauração antes. Continuar?",
                "Desempenho e latência", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _busy = true;
        RenderResults();
        Say("Aplicando...", "WarnBrush");
        try
        {
            // o que já está aplicado fica de fora; ajuste sem aparelho neste PC (state null) não tem o que mudar
            var tweaks = await Task.Run(() => AppServices.Tweaks.Where(t => ids.Contains(t.Id)).Where(t => t.IsApplied() == false).ToList());
            var results = await Task.Run(() => OperationQueue.Shared.Run(tweaks.Select(t => (IOperation)new TweakOperation(t, apply: true)).ToList()));
            if (_on.HasFlag(PerfTarget.Pad))
            {
                var (direct, high) = PadCompetitive.ProgramOptions(_level);
                AppServices.Settings.PadHighPriorityRead = direct;
                AppServices.Settings.PadTimerResolution = high;
            }
            AppServices.Settings.PadCompetitiveLevel = _level;
            AppServices.Settings.Save();
            var failed = results.Where(r => r.State == OperationState.Failed).ToList();
            bool restart = results.Any(r => r.State == OperationState.RebootRequired);
            if (failed.Count > 0) Say($"{failed.Count} ajuste(s) não entraram: {string.Join("; ", failed.Select(r => r.Message))}", "BadBrush");
            else Say((tweaks.Count == 0 ? "Já estava tudo aplicado." : "Pronto.") + (restart ? " Reinicie o PC para valer tudo e meça de novo." : "")
                + (_level == CompetitiveLevel.Extreme && _on.HasFlag(PerfTarget.Pad) && PadMs() is > 2.1 ? " Para os 1000 Hz, clique em Ativar 1000 Hz (só PS4 e PS5, no cabo)." : ""), "OkBrush");
        }
        finally
        {
            _busy = false;
            Render();
        }
    }

    private async Task UndoAsync()
    {
        if (_busy) return;
        _busy = true;
        RenderResults();
        Say("Desfazendo...", "WarnBrush");
        try
        {
            var tweaks = await Task.Run(() => AppServices.Tweaks.Where(t => PerfPlan.UndoIds.Contains(t.Id) && t.HasBackup).ToList());
            var results = await Task.Run(() => OperationQueue.Shared.Run(tweaks.Select(t => (IOperation)new TweakOperation(t, apply: false)).ToList()));
            AppServices.Settings.PadHighPriorityRead = AppServices.Settings.PadTimerResolution = false;
            AppServices.Settings.PadCompetitiveLevel = null;
            AppServices.Settings.Save();
            int failed = results.Count(r => r.State == OperationState.Failed);
            Say(failed > 0 ? $"{failed} ajuste(s) não voltaram. Tente pela Central Desfazer." : "Desfeito. Os ajustes gerais do Windows (energia do USB e prioridade de jogos) ficam na Central Desfazer.", failed > 0 ? "BadBrush" : "OkBrush");
        }
        finally
        {
            _busy = false;
            Render();
        }
    }
}
