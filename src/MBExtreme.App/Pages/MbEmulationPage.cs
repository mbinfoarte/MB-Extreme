using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MBExtreme.Core.Gamepads;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Controle · Emulação: o jogo enxerga o seu controle como Xbox 360, PS4 ou PS5. Escolher, ligar, e os drivers à mão.</summary>
internal sealed class MbEmulationPage : MbControlPageBase
{
    private static readonly (VirtualTarget Target, string Name, string Sub)[] Targets =
    {
        (VirtualTarget.Xbox360, "Xbox 360", "Funciona em quase tudo"), (VirtualTarget.DualShock4, "PS4", "Ícones de PS4"),
        (VirtualTarget.DualSense, "PS5", "Ícones de PS5 e giroscópio"), (VirtualTarget.DualSenseEdge, "PS5 Edge", "Com botões de trás"),
    };

    private readonly EmulationSettings _e = AppServices.Settings.Emulation;
    private readonly TextBlock _mine = PadUi.Muted("", 13), _seen = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(PadParts.Yellow), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ContentControl _targets = new(), _cards = new();
    private readonly Button _toggle = PadUi.Button("Ligar emulação", primary: true);
    private readonly TextBlock _status = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
    private readonly UniformGrid _parts = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly Border _drivers;
    private IReadOnlyList<DriverComponent> _list = Array.Empty<DriverComponent>();

    public MbEmulationPage()
    {
        // seu controle → o que o jogo vê
        var flow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        flow.Children.Add(Side("Seu controle", _mine, PadUi.Res("TextBrush")));
        flow.Children.Add(new TextBlock { Text = "\uE72A", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 32, Foreground = new SolidColorBrush(PadParts.Yellow), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(34, 0, 34, 0) });
        flow.Children.Add(Side("O jogo vê", _seen, new SolidColorBrush(PadParts.Yellow)));
        Body.Children.Add(PadParts.Card(flow));

        var title = PadParts.Title("Escolha o que o jogo vai ver", 14.5);
        title.Margin = new Thickness(0, 0, 0, 10);
        Body.Children.Add(title);
        Body.Children.Add(_targets);
        _toggle.FontSize = 19;
        _toggle.Padding = new Thickness(14, 14, 14, 14);
        _toggle.Margin = new Thickness(0, 14, 0, 14);
        _toggle.Click += async (_, _) => await ToggleAsync();
        Body.Children.Add(_toggle);
        Body.Children.Add(_status);
        Body.Children.Add(_cards);

        // drivers: só abrem quando a pessoa pede
        var box = new StackPanel();
        var head = new DockPanel();
        var update = PadParts.Small("Atualizar tudo", () => _ = UpdateAllAsync());
        update.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(update, Dock.Right);
        head.Children.Add(update);
        head.Children.Add(PadParts.Title("Drivers"));
        box.Children.Add(head);
        box.Children.Add(_parts);
        var hide = new CheckBox { Content = "Esconder o controle original dos jogos", IsChecked = _e.HidePhysical, FontSize = 13, Margin = new Thickness(0, 12, 0, 0) };
        hide.Click += (_, _) => { _e.HidePhysical = hide.IsChecked == true; AppServices.Settings.Save(); Check(); };
        box.Children.Add(hide);
        box.Children.Add(PadUi.Muted("Xbox e PS4 usam o ViGEmBus. PS5 e PS5 Edge usam o VIIPER. Os dois são gratuitos e vêm do site oficial. Deixe o MB aberto (pode minimizar) enquanto joga.", 12));
        _drivers = PadParts.Card(box);
        _drivers.Visibility = Visibility.Collapsed;
        Body.Children.Add(_drivers);

        Action engine = () => Dispatcher.BeginInvoke(new Action(ShowEngine));
        Loaded += (_, _) => { AppServices.Emulation.Changed += engine; Check(); ShowEngine(); };
        Unloaded += (_, _) => AppServices.Emulation.Changed -= engine;
        FillTargets();
        Check();
        ShowEngine();
    }

    private static StackPanel Side(string title, TextBlock name, Brush color)
    {
        var st = new StackPanel { MinWidth = 150 };
        st.Children.Add(new TextBlock { Text = "\uE7FC", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 62, Foreground = color, HorizontalAlignment = HorizontalAlignment.Center });
        var t = PadParts.Title(title, 14);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        st.Children.Add(t);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        st.Children.Add(name);
        return st;
    }

    protected override void Slow()
    {
        var d = AppServices.Pads.Current;
        _mine.Text = d is null ? "Nenhum conectado" : AppServices.Pads.DisplayName(d);
    }

    private void FillTargets()
    {
        _seen.Text = Targets.First(t => t.Target == _e.Target).Name;
        _targets.Content = PadParts.Tiles(4, 12, Targets.Select(t => (UIElement)PadParts.Pick("\uE7FC", t.Name, t.Sub, _e.Target == t.Target, () =>
        {
            _e.Target = t.Target;
            AppServices.Settings.Save();
            FillTargets();
            Check();
            if (AppServices.Emulation.Running) AppServices.Emulation.Start();
        })).ToList());
    }

    private void ShowEngine()
    {
        bool on = AppServices.Emulation.Running;
        if (!PadDriverInstall.Busy) _toggle.Content = on ? "Desligar emulação" : "Ligar emulação";
        Say(AppServices.Emulation.Status, on ? "OkBrush" : "WarnBrush");
        if (!on && AppServices.Emulation.Status.StartsWith("Desligada", StringComparison.Ordinal)) _status.Visibility = Visibility.Collapsed;
    }

    private void Say(string text, string brush)
    {
        _status.Text = text;
        _status.Foreground = PadUi.Res(brush);
        _status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Liga ou desliga. Se falta o driver do controle escolhido, instala antes.</summary>
    private async Task ToggleAsync()
    {
        if (AppServices.Emulation.Running) { AppServices.Emulation.Stop(); return; }
        if (AppServices.Pads.Current is null) { Say("Conecte o controle primeiro, pelo cabo ou pelo Bluetooth.", "WarnBrush"); return; }
        if (!EmulationDrivers.ReadyFor(_list, _e.Target) && !await InstallAsync(NeededId)) return;
        AppServices.Emulation.Start();
    }

    private string NeededId => _e.Target is VirtualTarget.DualSense or VirtualTarget.DualSenseEdge ? "viiper" : "vigem";

    // ------------------------------------------------------------ drivers

    private void Check()
    {
        _list = EmulationDrivers.CheckWindows();
        bool ready = EmulationDrivers.ReadyFor(_list, _e.Target);
        bool hid = _list.Any(c => c.Id == "hidhide" && c.Installed);
        bool hidden = hid && _e.HidePhysical;
        var open = PadParts.Small(_drivers.Visibility == Visibility.Visible ? "Fechar" : "Ver drivers", () => { _drivers.Visibility = _drivers.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; Check(); });
        var install = PadParts.Small("Instalar", () => _ = InstallAsync(NeededId), primary: true);
        var one = PadParts.Small(hid ? "Esconder" : "Instalar", () =>
        {
            _e.HidePhysical = true;
            AppServices.Settings.Save();
            if (hid) Check(); else _ = InstallAsync("hidhide");
        }, primary: true);
        _cards.Content = PadUi.Columns(
            (ready ? PadParts.Status("OkBrush", "PC preparado", "Driver instalado", open) : PadParts.Status("WarnBrush", "Falta o driver", "Um clique instala", install), 1),
            (hidden ? PadParts.Status("OkBrush", "Só um controle no jogo", "O original fica escondido") : PadParts.Status("WarnBrush", "O jogo pode ver dois", "Esconda o controle original", one), 1),
            (PadParts.Status("", "Quer mudar botões ou mira?", "Agora fica em Ajustes finos", PadParts.Small("Abrir", () => MainWindow.Current?.Go("mbc-tune"))), 1));
        FillDrivers();
    }

    private static string Glyph(string id) => id switch { "vigem" or "viiper" => "\uE7FC", "hidhide" => "\uED1A", "fakerinput" => "\uE765", _ => "\uE74C" };

    private void FillDrivers()
    {
        _parts.Children.Clear();
        _parts.Columns = Math.Max(1, _list.Count);
        foreach (var c in _list)
        {
            int paren = c.Title.IndexOf(" (", StringComparison.Ordinal);
            string name = paren > 0 ? c.Title[..paren] : c.Title;
            var st = new StackPanel();
            var badge = GlassFx.Badge(Glyph(c.Id), PadParts.Yellow, 32);
            badge.HorizontalAlignment = HorizontalAlignment.Left;
            badge.Margin = new Thickness(0, 0, 0, 6);
            st.Children.Add(badge);
            st.Children.Add(new TextBlock { Text = name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            string brush = c.Installed ? "OkBrush" : c.Need == "opcional" ? "MutedBrush" : "WarnBrush";
            st.Children.Add(new TextBlock { Text = c.Installed ? "Instalado" : c.Need == "opcional" ? "Opcional" : "Falta instalar", FontSize = 12, Foreground = PadUi.Res(brush), Margin = new Thickness(0, 0, 0, 8) });
            string id = c.Id, url = c.Url;
            bool direct = DriverDownloads.For(id) is not null;
            var action = PadParts.Small(c.Installed ? (direct ? "Atualizar" : "Reinstalar") : direct ? "Instalar" : "Baixar", () => { if (direct) _ = InstallAsync(id); else PadUi.Open(url); }, primary: !c.Installed && c.Need != "opcional");
            action.HorizontalAlignment = HorizontalAlignment.Left;
            action.ToolTip = "Baixa a versão mais nova do site oficial. Botão direito: abrir o site.";
            action.MouseRightButtonUp += (_, _) => PadUi.Open(url);
            st.Children.Add(action);
            _parts.Children.Add(new Border { Background = PadUi.Res("Surface2Brush"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 8, 0), Child = st, ToolTip = c.Title + "\n" + c.Purpose });
        }
    }

    /// <summary>Baixa e instala um componente, mostrando o andamento embaixo do botão grande.</summary>
    private async Task<bool> InstallAsync(string id)
    {
        if (DriverDownloads.For(id) is not { } package) { PadUi.Open(_list.First(c => c.Id == id).Url); return false; }
        string title = _list.First(c => c.Id == id).Title;
        _toggle.IsEnabled = false;
        try
        {
            var (ok, text) = await PadDriverInstall.RunAsync(package, title, t => Say($"{title}: {t}", "MutedBrush"));
            string note = $"{title}: {text}";
            Check();
            Say(note, ok ? "OkBrush" : "WarnBrush");
            return ok && !text.Contains("Reinicie", StringComparison.Ordinal);
        }
        finally { _toggle.IsEnabled = true; }
    }

    /// <summary>Atualiza um por um os componentes já instalados que o programa sabe baixar.</summary>
    private async Task UpdateAllAsync()
    {
        foreach (string id in _list.Where(c => c.Installed && DriverDownloads.For(c.Id) is not null).Select(c => c.Id).ToList()) await InstallAsync(id);
    }
}
