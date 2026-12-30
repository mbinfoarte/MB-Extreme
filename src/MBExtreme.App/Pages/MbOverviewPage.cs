using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MBExtreme.Core.Gamepads;
using MBExtreme.Core.Operations;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Controle · Meu controle: o controle ao vivo, o botão que prepara o PC, o perfil do jogo e a resposta.</summary>
internal sealed class MbOverviewPage : MbControlPageBase
{
    private static readonly (string Label, string Profile)[] Quick = { ("Tiro (FPS)", "Tiro (FPS)"), ("Futebol", "Esporte (futebol)"), ("Corrida", "Corrida"), ("Aventura", "Aventura / RPG") };

    private readonly PadView _pad = new();
    private readonly TextBlock _name = PadParts.Title("", 20), _dot = new() { Text = "●", FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private readonly StackPanel _pills = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _rumble = PadUi.Button("Testar vibração"), _change = PadUi.Button("Trocar controle"), _more = PadUi.Button("Mais sobre o controle");
    private readonly StackPanel _checks = new() { Margin = new Thickness(0, 10, 0, 12) };
    private readonly Button _prepare = PadUi.Button("Preparar agora", primary: true);
    private readonly TextBlock _prepareNote = PadUi.Muted("", 12);
    private readonly ContentControl _profiles = new();
    private readonly TextBlock _profileNote = PadUi.Muted("", 12);
    private readonly TextBlock _ms = PadParts.Title("", 14.5), _msNote = PadUi.Muted("", 12.5);
    private readonly Border _details;
    private readonly UniformGrid _info = new() { Columns = 4 }, _features = new() { Columns = 4 };
    private List<(string, string)> _rows = new();
    private IReadOnlyList<PadFeature> _feat = Array.Empty<PadFeature>();
    private string _pillKey = "?";
    private bool _busy;

    public MbOverviewPage()
    {
        // o controle, grande e ao vivo
        var head = new DockPanel();
        DockPanel.SetDock(_pills, Dock.Right);
        head.Children.Add(_pills);
        var who = new StackPanel { Orientation = Orientation.Horizontal };
        who.Children.Add(_dot);
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        who.Children.Add(_name);
        head.Children.Add(who);
        _rumble.Click += (_, _) => AppServices.Pads.Rumble(200, 200, 600);
        _change.Click += (_, _) => { if (AppServices.Pads.Current is null) PadUi.Open("ms-settings:bluetooth"); else OpenMenu(); };
        _more.Click += (_, _) =>
        {
            bool open = _details!.Visibility != Visibility.Visible;
            _details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            _more.Content = open ? "Mostrar menos" : "Mais sobre o controle";
            if (open) FillDetails();
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var b in new[] { _rumble, _change, _more }) buttons.Children.Add(b);
        var big = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        big.Children.Add(head);
        big.Children.Add(buttons);
        big.Children.Add(new Viewbox { Child = _pad, Stretch = Stretch.Uniform, MinHeight = 330, MaxHeight = 430, Margin = new Thickness(10, 14, 10, 6) });

        // preparar o PC
        var prepare = new StackPanel();
        prepare.Children.Add(PadParts.Title("Preparar o PC", 19));
        prepare.Children.Add(PadUi.Muted("Um clique deixa tudo pronto para o controle.", 12.5));
        prepare.Children.Add(_checks);
        _prepare.FontSize = 15;
        _prepare.Padding = new Thickness(14, 11, 14, 11);
        _prepare.Margin = new Thickness(0);
        _prepare.Click += async (_, _) => await PrepareAsync();
        prepare.Children.Add(_prepare);
        _prepareNote.Margin = new Thickness(0, 8, 0, 0);
        _prepareNote.Visibility = Visibility.Collapsed;
        prepare.Children.Add(_prepareNote);

        // perfil do jogo
        var profile = new StackPanel();
        var profileHead = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var all = PadParts.Small("Mais perfis", () => MainWindow.Current?.Go("pad-profiles"));
        DockPanel.SetDock(all, Dock.Right);
        profileHead.Children.Add(all);
        profileHead.Children.Add(PadParts.Title("Perfil do jogo"));
        profile.Children.Add(profileHead);
        profile.Children.Add(_profiles);
        _profileNote.Margin = new Thickness(0, 8, 0, 0);
        profile.Children.Add(_profileNote);

        // resposta
        var response = new DockPanel();
        var better = PadParts.Small("Melhorar", () => MainWindow.Current?.Go("mbc-perf"), primary: true);
        better.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(better, Dock.Right);
        response.Children.Add(better);
        var text = new StackPanel();
        text.Children.Add(_ms);
        text.Children.Add(_msNote);
        response.Children.Add(text);

        var side = new StackPanel();
        side.Children.Add(PadParts.Card(prepare, highlight: true));
        side.Children.Add(PadParts.Card(profile));
        side.Children.Add(PadParts.Card(response));
        Body.Children.Add(PadUi.Columns((PadParts.Card(big), 1.45), (side, 1)));

        // o que sai do caminho: informações do aparelho e recursos
        var details = new StackPanel();
        var detailsHead = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var copy = PadParts.Small("Copiar", () => PadParts.Copy(PadDetails.ToText("Controle · " + (AppServices.Pads.Current?.Name ?? "controle"), _rows, _feat)));
        DockPanel.SetDock(copy, Dock.Right);
        detailsHead.Children.Add(copy);
        detailsHead.Children.Add(PadParts.Title("Informações do aparelho"));
        details.Children.Add(detailsHead);
        details.Children.Add(_info);
        var featureTitle = PadParts.Title("Recursos deste controle");
        featureTitle.Margin = new Thickness(0, 8, 0, 10);
        details.Children.Add(featureTitle);
        details.Children.Add(_features);
        _details = PadParts.Card(details);
        _details.Visibility = Visibility.Collapsed;
        Body.Children.Add(_details);

        Action refresh = () => Dispatcher.BeginInvoke(new Action(FillProfiles));
        Loaded += (_, _) => { FillProfiles(); _ = CheckAsync(); PadProfileHub.Changed += refresh; };
        Unloaded += (_, _) => PadProfileHub.Changed -= refresh;
    }

    // ------------------------------------------------------------ ao vivo

    protected override void Live(PadState s)
    {
        var cur = AppServices.Pads.Current;
        _pad.Look = cur?.XInputSlot is not null ? PadLook.Xbox : cur?.Sony == PadModel.DualShock4 ? PadLook.DualShock4 : PadLook.DualSense;
        var light = AppServices.Settings.PadLight;
        _pad.LightColor = light.Enabled ? Color.FromRgb(light.R, light.G, light.B) : Color.FromRgb(0x2D, 0x6C, 0xFF);
        _pad.Show(s);
    }

    protected override void Slow()
    {
        var pads = AppServices.Pads;
        var cur = pads.Current;
        var s = pads.State;
        _dot.Foreground = PadUi.Res(cur is null ? "MutedBrush" : "OkBrush");
        _name.Text = cur is null ? "Nenhum controle conectado" : pads.DisplayName(cur);
        _pad.Opacity = cur is null ? 0.35 : 1;
        _rumble.IsEnabled = cur is not null;
        _change.Content = cur is null ? "Abrir o Bluetooth" : "Trocar controle";
        string link = cur?.Connection switch { PadConnection.Bluetooth => "Bluetooth", PadConnection.Usb => "Cabo USB", null => "", _ => "Xbox" };
        string battery = cur is null || s.Battery < 0 ? "" : $"Bateria {s.Battery}%" + (s.Charging ? " · carregando" : "");
        string key = link + "|" + battery;
        if (key != _pillKey)
        {
            _pillKey = key;
            _pills.Children.Clear();
            if (link.Length > 0) _pills.Children.Add(PadParts.Pill(link));
            if (battery.Length > 0) _pills.Children.Add(PadParts.Pill(battery, s.Battery <= 20 && !s.Charging ? "BadBrush" : "TextBrush"));
        }
        double hz = pads.RateHz;
        if (cur is null) { _ms.Text = "Resposta"; _msNote.Text = "Ligue pelo cabo ou segure PS + Create (PS5) ou PS + Share (PS4) até piscar."; }
        else if (hz <= 0) { _ms.Text = "Resposta"; _msNote.Text = "Mexa o controle para medir"; }
        else
        {
            double ms = 1000 / hz;
            _ms.Text = $"Resposta: {ms:0.#} ms";
            _msNote.Text = PerfPlan.Grade(ms) == 0 ? "Já está ótimo" : "Dá para baixar";
        }
        if (_details.Visibility == Visibility.Visible) FillDetails();
    }

    private void OpenMenu()
    {
        var pads = AppServices.Pads;
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), PlacementTarget = _change, Placement = PlacementMode.Top };
        void Add(string text, Action click, bool on = false)
        {
            var item = new MenuItem { Header = on ? "✓  " + text : text, Style = (Style)FindResource("DarkMenuItem") };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        foreach (var d in pads.Devices)
        {
            string key = d.Key;
            Add($"{pads.DisplayName(d)} · {(d.Connection == PadConnection.Bluetooth ? "Bluetooth" : d.Connection == PadConnection.Usb ? "Cabo USB" : "Xbox")}", () => { AppServices.Pads.Select(key); Slow(); }, key == pads.Current?.Key);
        }
        menu.Items.Add(new Separator());
        Add("Conectar outro pelo Bluetooth", () => PadUi.Open("ms-settings:bluetooth"));
        if (pads.Current?.Connection == PadConnection.Bluetooth) Add("Desligar este controle", PadStatusStrip.TurnOff);
        Add("Mudar o nome", Rename);
        menu.IsOpen = true;
    }

    private void Rename()
    {
        var pads = AppServices.Pads;
        string? key = pads.Info?.BluetoothAddress ?? pads.Info?.Serial;
        if (pads.Current is null || key is null)
        {
            MessageBox.Show("Conecte um controle PlayStation para dar um nome a ele.", "Controle", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dialog = new FormDialog(Window.GetWindow(this), "Renomear controle", "O nome aparece nas telas do Controle.", "Salvar");
        var name = dialog.Text("Nome", pads.DisplayName(pads.Current), 40);
        if (dialog.ShowDialog() != true) return;
        AppServices.Settings.PadNames[key] = name().Trim();
        AppServices.Settings.Save();
        Slow();
    }

    // ------------------------------------------------------------ preparar o PC

    private readonly record struct PcState(bool Driver, bool HidHide, bool Hidden, bool Power);

    private static PcState ReadPc()
    {
        var drivers = EmulationDrivers.CheckWindows();
        bool? Applied(string id) => AppServices.Tweaks.FirstOrDefault(t => t.Id == id)?.IsApplied();
        bool hid = drivers.Any(d => d.Id == "hidhide" && d.Installed);
        // null = não há aparelho para mudar: não é pendência
        return new PcState(EmulationDrivers.Ready(drivers), hid, hid && AppServices.Settings.Emulation.HidePhysical, Applied(PadCompetitive.UsbPower) != false && Applied("power-usb-suspend") != false);
    }

    private async Task<PcState> CheckAsync()
    {
        var pc = await Task.Run(ReadPc);
        _checks.Children.Clear();
        foreach (var (ok, text) in new[] { (pc.Driver, "Driver do controle virtual"), (pc.Power, "USB sem economia de energia"), (pc.Hidden, "Controle duplicado escondido") })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
            row.Children.Add(new TextBlock { Text = ok ? "✓" : "!", Width = 22, FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = PadUi.Res(ok ? "OkBrush" : "WarnBrush") });
            row.Children.Add(new TextBlock { Text = text, FontSize = 14 });
            _checks.Children.Add(row);
        }
        if (!_busy)
        {
            bool ready = pc is { Driver: true, Power: true, Hidden: true };
            _prepare.Content = ready ? "Tudo pronto" : "Preparar agora";
            _prepare.IsEnabled = !ready;
        }
        return pc;
    }

    private void Note(string text, string brush)
    {
        _prepareNote.Text = text;
        _prepareNote.Foreground = PadUi.Res(brush);
        _prepareNote.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Um clique: instala os drivers que faltam, tira a economia de energia do USB e esconde o controle duplicado.</summary>
    private async Task PrepareAsync()
    {
        if (_busy) return;
        _busy = true;
        _prepare.IsEnabled = false;
        _prepare.Content = "Preparando...";
        var problems = new List<string>();
        string last = "";
        try
        {
            var pc = await CheckAsync();
            foreach (var (missing, id, title) in new[] { (!pc.Driver, "vigem", "Controle virtual"), (!pc.HidHide, "hidhide", "Esconder o controle duplicado") })
            {
                if (!missing || DriverDownloads.For(id) is not { } package) continue;
                var (ok, text) = await PadDriverInstall.RunAsync(package, title, t => Note($"{title}: {t}", "MutedBrush"));
                if (!ok) problems.Add($"{title}: {text}"); else if (text.Contains("Reinicie")) last = "Reinicie o PC para terminar.";
            }
            if (!pc.Power)
            {
                Note("Tirando a economia de energia do USB...", "MutedBrush");
                string[] ids = { "power-usb-suspend", PadCompetitive.UsbPower };
                var results = await Task.Run(() => OperationQueue.Shared.Run(AppServices.Tweaks.Where(t => ids.Contains(t.Id) && t.IsApplied() == false).Select(t => (IOperation)new TweakOperation(t, apply: true)).ToList()));
                problems.AddRange(results.Where(r => r.State == OperationState.Failed).Select(r => "USB: " + r.Message));
                if (results.Any(r => r.State == OperationState.RebootRequired)) last = "Reinicie o PC para terminar.";
            }
            if (!AppServices.Settings.Emulation.HidePhysical)
            {
                AppServices.Settings.Emulation.HidePhysical = true;
                AppServices.Settings.Save();
            }
        }
        finally
        {
            _busy = false;
            await CheckAsync();
            Note(problems.Count > 0 ? string.Join("\n", problems) : ("Pronto. " + last).Trim(), problems.Count > 0 ? "WarnBrush" : "OkBrush");
        }
    }

    // ------------------------------------------------------------ perfil do jogo

    private void FillProfiles()
    {
        var active = PadProfileHub.Active;
        _profiles.Content = PadParts.Tiles(2, 8, Quick.Select(q => (UIElement)PadParts.Option(q.Label, active?.Name == q.Profile, () =>
        {
            if (PadProfileHub.All().FirstOrDefault(p => p.Name == q.Profile) is { } p) PadProfileHub.Activate(p);
        })).ToList());
        bool other = active is not null && Quick.All(q => q.Profile != active.Name);
        _profileNote.Text = other ? "Em uso: " + active!.Name : "Vale com a emulação ligada.";
        _profileNote.Foreground = PadUi.Res(other ? "AccentBrush" : "MutedBrush");
    }

    // ------------------------------------------------------------ informações do aparelho

    private static Border Box(string label, string value, string brush = "TextBrush")
    {
        var st = new StackPanel();
        st.Children.Add(PadUi.Muted(label, 11));
        st.Children.Add(new TextBlock { Text = value, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = PadUi.Res(brush) });
        return new Border { Background = PadUi.Res("Surface2Brush"), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 8, 8), Child = st };
    }

    private void FillDetails()
    {
        var pads = AppServices.Pads;
        var cur = pads.Current;
        _rows = new List<(string, string)>();
        _feat = Array.Empty<PadFeature>();
        if (cur is not null)
        {
            var info = pads.Info;
            var s = pads.State;
            double hz = pads.RateHz;
            _rows.Add(("Nome", pads.DisplayName(cur)));
            _rows.Add(("Tipo", cur.Name));
            _rows.Add(("Ligação", cur.Connection switch { PadConnection.Bluetooth => "Bluetooth", PadConnection.Usb => "Cabo USB", _ => "XInput (Windows)" }));
            if (cur.Hid is { } hid) _rows.Add(("VID:PID", $"054C:{hid.Product:X4}"));
            if (info?.BluetoothAddress is { } mac) _rows.Add(("Endereço (MAC)", mac));
            if (info?.Serial is { } serial && serial != info.BluetoothAddress) _rows.Add(("Número de série", serial));
            if (info?.Firmware is { } fw) _rows.Add(("Firmware", fw));
            if (info?.BuildDate is { Length: > 0 } date) _rows.Add(("Data do firmware", date));
            if (info?.Board is { } board) _rows.Add(("Placa", board));
            if (info?.Color is { } color) _rows.Add(("Cor", color));
            if (info?.LooksClone == true) _rows.Add(("Atenção", "Parece paralelo: " + info.CloneReason));
            if (s.Battery >= 0) _rows.Add(("Bateria", s.Charging ? $"{s.Battery}% · carregando" : s.Cable ? $"{s.Battery}% · no cabo" : $"{s.Battery}%"));
            _rows.Add(("Taxa medida", hz > 0 ? $"{hz:0} Hz ({1000 / hz:0.0} ms)" : "parado (mexa um analógico)"));
            if (pads.ConnectedAt is { } at) _rows.Add(("Tempo conectado", PadDetails.Duration(DateTime.Now - at)));
            _feat = cur.Sony is { } model ? PadDetails.Features(model, cur.Connection)
                : new[] { new PadFeature("Vibração", true), new PadFeature("Gatilhos com vibração (Xbox One/Series)", true, "Pelo app Acessórios Xbox") };
        }
        _info.Children.Clear();
        foreach (var (label, value) in _rows) _info.Children.Add(Box(label, value));
        if (_rows.Count == 0) _info.Children.Add(PadUi.Muted("Conecte um controle.", 13));
        _features.Children.Clear();
        foreach (var f in _feat) _features.Children.Add(Box(f.Name, f.Note.Length > 0 ? f.Note : f.Supported ? "Sim" : "Não", f.Supported ? "OkBrush" : "WarnBrush"));
    }
}
