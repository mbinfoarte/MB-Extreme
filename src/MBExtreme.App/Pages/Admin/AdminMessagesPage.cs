using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Conta › Mensagens: escreve uma vez e manda como aviso no computador, e-mail ou WhatsApp, para todos ou só para quem escolher.
/// E-mail e WhatsApp só vão para quem aceitou receber (o servidor confere).
/// </summary>
public sealed class AdminMessagesPage : AdminPageBase
{
    private static (string Audience, string Value, string Name)? s_wanted;

    private static readonly (string Key, string Title)[] Audiences = { ("todos", "Todos"), ("gratis", "Plano grátis"), ("com_plano", "Com plano"), ("sem_conta", "Sem conta"), ("grupo", "Um grupo"), ("cliente", "Um cliente"), ("pc", "Um computador") };
    private static readonly (string Key, string Title)[] Kinds = { ("promocao", "Promoção"), ("novidade", "Novidade"), ("aviso", "Aviso importante") };
    private static readonly (string Key, string Title)[] Links = { ("planos", "Ver planos"), ("whatsapp", "Falar no WhatsApp"), ("tela", "Abrir uma tela do programa"), ("nenhum", "Sem botão") };

    private readonly HashSet<string> _channels = new() { "pc" };
    private readonly Filters _audience, _kind, _link;
    private readonly ComboBox _who = new() { Margin = new Thickness(0, 2, 0, 6), Visibility = Visibility.Collapsed, FontSize = 13 }, _screen = new() { Margin = new Thickness(0, 2, 0, 6), Visibility = Visibility.Collapsed, FontSize = 13 };
    private readonly TextBox _title, _text, _when;
    private readonly Border _whenRow = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _reach, _pvTitle = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, _pvText = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _pvButtons = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0) }, _people = new();
    private readonly ContentControl _sent = new() { Focusable = false };
    private readonly List<Button> _send = new();
    private CentralPcs? _pcs;
    private List<CentralCustomer> _customers = new();
    private CentralReach? _reached;
    private string _reachKey = "";

    private sealed record Pick(string Value, string Name) { public override string ToString() => Name; }

    public AdminMessagesPage() : base("Mensagens", "Escreva uma vez e escolha por onde mandar.")
    {
        var form = new StackPanel();
        TextBlock Step(string t) { var b = Muted(t, 12.5); b.Margin = new Thickness(0, form.Children.Count == 0 ? 0 : 10, 0, 6); return b; }

        form.Children.Add(Step("1. Por onde"));
        var channels = new WrapPanel();
        foreach (var (key, name) in new[] { ("pc", "Aviso no computador"), ("email", "E-mail"), ("whatsapp", "WhatsApp") })
        {
            var chip = InviteApi.Chip(name, on => { if (on) _channels.Add(key); else _channels.Remove(key); ShowReach(); });
            chip.IsChecked = _channels.Contains(key);
            channels.Children.Add(chip);
        }
        form.Children.Add(channels);

        form.Children.Add(Step("2. Para quem"));
        _audience = new Filters("todos", () => { FillWho(); _ = ReachAsync(); }, Audiences);
        form.Children.Add(_audience);
        System.Windows.Automation.AutomationProperties.SetName(_who, "Quem recebe");
        _who.SelectionChanged += (_, _) => _ = ReachAsync();
        form.Children.Add(_who);

        form.Children.Add(Step("3. Tipo"));
        _kind = new Filters("promocao", () => { }, Kinds);
        form.Children.Add(_kind);

        form.Children.Add(Step("4. Mensagem"));
        (var titleHost, _title) = Field("Título");
        _title.MaxLength = 80;
        _title.TextChanged += (_, _) => Preview();
        form.Children.Add(titleHost);
        (var textHost, _text) = Field("Texto curto e claro");
        _text.MaxLength = 400;
        _text.AcceptsReturn = true;
        _text.TextWrapping = TextWrapping.Wrap;
        _text.Height = 92;
        _text.VerticalContentAlignment = VerticalAlignment.Top;
        textHost.Children.OfType<TextBlock>().First().VerticalAlignment = VerticalAlignment.Top;
        textHost.Children.OfType<TextBlock>().First().Margin = new Thickness(15, 9, 8, 0);
        textHost.Margin = new Thickness(0, 8, 0, 0);
        _text.TextChanged += (_, _) => Preview();
        form.Children.Add(textHost);

        form.Children.Add(Step("Botão"));
        _link = new Filters("planos", () => { _screen.Visibility = _link!.Value == "tela" ? Visibility.Visible : Visibility.Collapsed; Preview(); }, Links);
        form.Children.Add(_link);
        System.Windows.Automation.AutomationProperties.SetName(_screen, "Tela que abre");
        foreach (var i in NavigationMap.Sidebar.SelectMany(s => s.Items).Where(i => !NavigationMap.IsAdmin(i.Key)).OrderBy(i => i.Title, StringComparer.Create(Br, true))) _screen.Items.Add(new Pick(i.Key, i.Title));
        _screen.SelectedIndex = 0;
        form.Children.Add(_screen);

        (var whenHost, _when) = Field("Dia e hora, como 15/01/2027 09:00");
        var whenLine = new DockPanel();
        var schedule = Mini("Confirmar agendamento", async () => await SendAsync(later: true), true);
        schedule.Padding = new Thickness(14, 7, 14, 7);
        schedule.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(schedule, Dock.Right);
        whenLine.Children.Add(schedule);
        whenLine.Children.Add(whenHost);
        _whenRow.Child = whenLine;
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(Mini("Enviar agora", async () => await SendAsync(later: false), true));
        buttons.Children.Add(Mini("Agendar", () =>
        {
            _whenRow.Visibility = _whenRow.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (_when.Text.Length == 0) _when.Text = DateTime.Today.AddDays(1).AddHours(9).ToString("dd/MM/yyyy HH:mm", Br);
        }));
        buttons.Children.Add(Mini("Testar em mim", async () => await TestAsync()));
        foreach (Button b in buttons.Children) { b.Padding = new Thickness(18, 8, 18, 8); b.FontSize = 13; _send.Add(b); }
        _send.Add(schedule);
        form.Children.Add(buttons);
        form.Children.Add(_whenRow);

        var left = new StackPanel();
        left.Children.Add(CardOf(form));
        _reach = Muted("", 12);
        left.Children.Add(_reach);
        left.Children.Add(_people);

        var right = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        right.Children.Add(Muted("Como o cliente vê, mesmo com o programa fechado na bandeja", 12.5));
        right.Children.Add(Screen());
        right.Children.Add(CardOf(_sent));
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        Body.Children.Add(grid);
        Preview();
        Loaded += (_, _) => Wanted();
    }

    /// <summary>Abre a tela com o destino já escolhido.</summary>
    internal static void Open(string audience, string value, string name)
    {
        s_wanted = (audience, value, name);
        MainWindow.Current?.OpenFromToast("adm-messages");
    }

    private void Wanted()
    {
        if (s_wanted is not { } w || _pcs is null) return;
        s_wanted = null;
        _audience.Set(w.Audience);
        FillWho();
        var found = _who.Items.Cast<Pick>().FirstOrDefault(p => p.Value == w.Value);
        if (found is null) _who.Items.Add(found = new Pick(w.Value, w.Name));
        _who.SelectedItem = found;
        _ = ReachAsync();
    }

    protected override async Task LoadAsync()
    {
        var pcs = InviteApi.Central.CallAsync<CentralPcs>("computers");
        var customers = InviteApi.Central.CallAsync<CentralCustomers>("customers");
        var sent = InviteApi.Central.CallAsync<SentMessages>("messages");
        await Task.WhenAll(pcs, customers, sent);
        _pcs = pcs.Result;
        _customers = customers.Result.Customers;
        string? keep = (_who.SelectedItem as Pick)?.Value;
        FillWho();
        if (keep is not null && _who.Items.Cast<Pick>().FirstOrDefault(p => p.Value == keep) is { } same) _who.SelectedItem = same;
        ShowSent(sent.Result.Items);
        Wanted();
        _reachKey = "";
        await ReachAsync();
    }

    private void FillWho()
    {
        var names = StringComparer.Create(Br, true);
        var list = _pcs is null ? Enumerable.Empty<Pick>() : _audience.Value switch
        {
            "grupo" => _pcs.Groups.Select(g => new Pick(g.Id, g.Name)),
            "cliente" => _customers.Select(c => new Pick(c.Uid, c.Name.Length > 0 ? $"{c.Name} ({c.Email})" : c.Email)),
            "pc" => _pcs.Items.Select(p => new Pick(p.DeviceId, p.Name.Length > 0 ? $"{p.PcName} ({p.Name})" : p.PcName)),
            _ => Enumerable.Empty<Pick>(),
        };
        _who.Items.Clear();
        foreach (var p in list.OrderBy(p => p.Name, names)) _who.Items.Add(p);
        _who.Visibility = NeedsWho ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool NeedsWho => _audience.Value is "grupo" or "cliente" or "pc";
    private string Value => NeedsWho ? (_who.SelectedItem as Pick)?.Value ?? "" : "";

    // ------------------------------------------------------------ quem recebe

    private async Task ReachAsync()
    {
        string key = _audience.Value + "|" + Value;
        if (key == _reachKey) return;
        _reachKey = key;
        _reached = null;
        _people.Children.Clear();
        if (NeedsWho && Value.Length == 0) { _reach.Text = _who.Items.Count == 0 ? "Ainda não há nenhum para escolher." : "Escolha quem vai receber."; return; }
        try
        {
            var r = await InviteApi.Central.CallAsync<CentralReach>("reach", new { audience = _audience.Value, value = Value });
            if (_reachKey != key) return;   // a pessoa já trocou a escolha
            _reached = r;
            ShowReach();
        }
        catch (LicenseNetworkException ex) { if (_reachKey == key) { _reachKey = ""; _reach.Text = ex.Message; } }
    }

    private void ShowReach()
    {
        if (_reached is not { } r) return;
        var lines = new List<string>();
        if (_channels.Contains("pc")) lines.Add($"Aviso no computador: {r.Pcs} {(r.Pcs == 1 ? "PC" : "PCs")}. Quem está desligado recebe quando ligar.");
        if (_channels.Contains("email")) lines.Add($"E-mail: {r.Email} {(r.Email == 1 ? "pessoa aceitou" : "pessoas aceitaram")} receber.");
        if (_channels.Contains("whatsapp")) lines.Add($"WhatsApp: {r.Whatsapp.Count} {(r.Whatsapp.Count == 1 ? "pessoa aceitou" : "pessoas aceitaram")}. A mensagem abre pronta e você aperta enviar em cada cliente.");
        _reach.Text = string.Join("\n", lines);
        if (!_channels.Contains("whatsapp")) _people.Children.Clear();
    }

    private void ShowPeople(string title, string text)
    {
        _people.Children.Clear();
        if (_reached is null || _reached.Whatsapp.Count == 0) return;
        _people.Children.Add(Section("WhatsApp: aperte em cada cliente", _reached.Whatsapp.Count));
        var wrap = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var p in _reached.Whatsapp)
        {
            string hello = p.Hello.Length > 0 ? $"Olá, {p.Hello}!" : "Olá!";
            string extra = _link.Value == "planos" ? "\n\n" + MBExtreme.Core.AppInfo.SiteUrl : "";
            if (CentralRules.WhatsApp(p.Phone, $"{hello}\n\n*{title}*\n{text}{extra}") is not { } url) continue;
            Button b = null!;
            b = Mini(p.Name.Length > 0 ? p.Name : p.Phone, () => { InviteApi.Open(url); b.Opacity = 0.5; });
            b.Padding = new Thickness(12, 5, 12, 5);
            b.Margin = new Thickness(0, 0, 6, 6);
            wrap.Children.Add(b);
        }
        _people.Children.Add(wrap);
    }

    // ------------------------------------------------------------ envio

    private bool Check(out string title, out string text)
    {
        title = _title.Text.Trim();
        text = _text.Text.Trim();
        if (title.Length >= 2 && text.Length >= 2) return true;
        SetStatus("Escreva o título e o texto.", "WarnBrush");
        return false;
    }

    private object Data(string channel, string title, string text, long? startAt, bool test)
    {
        string audience = _audience.Value, value = Value, kind = _kind.Value, link = _link.Value, screen = link == "tela" ? ((Pick)_screen.SelectedItem).Value : "", button = ButtonText;
        return startAt is { } at ? new { channel, audience, value, kind, title, text, link, screen, button, startAt = at, test } : new { channel, audience, value, kind, title, text, link, screen, button, test };
    }

    private string ButtonText => _link.Value switch { "planos" => "Ver planos", "whatsapp" => "Falar no WhatsApp", "tela" => "Abrir", _ => "" };

    private async Task TestAsync()
    {
        if (!Check(out string title, out string text)) return;
        await Busy(async () =>
        {
            // o aviso aparece na hora aqui mesmo; o e-mail vai para o endereço da sua conta
            if (_channels.Contains("pc")) CornerToast.Show(new(title, text, ButtonText, () => { }, Urgent: true));
            if (_channels.Contains("email")) await InviteApi.Central.DoAsync("sendMessage", Data("email", title, text, null, true));
            SetStatus(_channels.Contains("email") ? "Teste enviado para o seu e-mail." : "Foi assim que o cliente vai ver.", "OkBrush");
        });
    }

    private async Task SendAsync(bool later)
    {
        if (!Check(out string title, out string text)) return;
        if (_channels.Count == 0) { SetStatus("Escolha por onde mandar.", "WarnBrush"); return; }
        if (NeedsWho && Value.Length == 0) { SetStatus("Escolha quem vai receber.", "WarnBrush"); return; }
        long? startAt = null;
        if (later)
        {
            if (!DateTime.TryParseExact(_when.Text.Trim(), new[] { "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm" }, Br, DateTimeStyles.None, out var at)) { SetStatus("Escreva o dia e a hora assim: 15/01/2027 09:00.", "WarnBrush"); return; }
            if (at < DateTime.Now || at > DateTime.Now.AddDays(90)) { SetStatus("Escolha uma data entre agora e os próximos 90 dias.", "WarnBrush"); return; }
            startAt = new DateTimeOffset(at).ToUnixTimeMilliseconds();
        }
        var server = _channels.Where(c => c != "whatsapp").ToList();
        if (later && server.Count == 0) { SetStatus("O WhatsApp não dá para agendar: você aperta enviar em cada cliente.", "WarnBrush"); return; }
        if (server.Count > 0 && _reached is { } r)
        {
            string who = NeedsWho ? (_who.SelectedItem as Pick)!.Name : Audiences.First(a => a.Key == _audience.Value).Title;
            var dialog = new FormDialog(Window.GetWindow(this), later ? "Agendar esta mensagem?" : "Enviar esta mensagem?", $"\"{title}\" para: {who}.", later ? "Agendar" : "Enviar");
            if (server.Contains("pc")) dialog.Note($"Aviso no computador: {r.Pcs}");
            if (server.Contains("email")) dialog.Note($"E-mail: {r.Email}");
            if (later) dialog.Note("Quando: " + _when.Text.Trim());
            dialog.ShowDialog();
            if (!dialog.Confirmed) return;
        }
        await Busy(async () =>
        {
            var done = new List<string>();
            var problems = new List<string>();
            // um caminho com problema não impede o outro
            foreach (string c in server.OrderBy(c => c == "email"))
                try { await InviteApi.Central.DoAsync("sendMessage", Data(c, title, text, startAt, false)); done.Add(c == "pc" ? "aviso no computador" : "e-mail"); }
                catch (LicenseNetworkException ex) { problems.Add((c == "pc" ? "Aviso no computador: " : "E-mail: ") + ex.Message); }
            if (_channels.Contains("whatsapp") && !later) ShowPeople(title, text);
            if (done.Count > 0)
            {
                _whenRow.Visibility = Visibility.Collapsed;
                try { ShowSent((await InviteApi.Central.CallAsync<SentMessages>("messages")).Items); }
                catch (LicenseNetworkException) { /* já foi enviada; a lista se atualiza depois */ }
            }
            string ok = done.Count > 0 ? (later ? "Agendado: " : "Enviado: ") + string.Join(" e ", done) + "." : _channels.Contains("whatsapp") && problems.Count == 0 ? "Aperte no nome de cada cliente para mandar no WhatsApp." : "";
            SetStatus((ok + " " + string.Join(" ", problems)).Trim(), problems.Count > 0 ? "WarnBrush" : "OkBrush");
        });
    }

    private async Task Busy(Func<Task> work)
    {
        foreach (var b in _send) b.IsEnabled = false;
        try { await work(); }
        catch (LicenseNetworkException ex) { SetStatus(ex.Message, "BadBrush"); }
        finally { foreach (var b in _send) b.IsEnabled = true; }
    }

    // ------------------------------------------------------------ prévia e últimos envios

    private Border Screen()
    {
        _pvText.Foreground = Brush("MutedBrush");
        var text = new StackPanel { Margin = new Thickness(11, 0, 0, 0) };
        text.Children.Add(_pvTitle);
        text.Children.Add(_pvText);
        text.Children.Add(_pvButtons);
        Border Logo(double size) => new()
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Paint(Yellow), VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = "MB", FontSize = size / 3, FontWeight = FontWeights.Black, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var body = new DockPanel();
        var logo = Logo(38);
        DockPanel.SetDock(logo, Dock.Left);
        body.Children.Add(logo);
        body.Children.Add(text);
        var toast = new Border { MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(30, 40, 12, 10), CornerRadius = new CornerRadius(13), Background = Brush("Surface2Brush"), BorderBrush = Paint(Yellow), BorderThickness = new Thickness(1.5), Padding = new Thickness(13), Child = body };
        var small = Logo(20);
        small.HorizontalAlignment = HorizontalAlignment.Right;
        small.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Border { Height = 32, Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x0E, 0x12)), Padding = new Thickness(0, 0, 14, 0), Child = small, CornerRadius = new CornerRadius(0, 0, 12, 12) };
        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(toast);
        return new Border { MinHeight = 260, Margin = new Thickness(0, 6, 0, 12), CornerRadius = new CornerRadius(12), Background = new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x5F), Color.FromRgb(0x4A, 0x2B, 0x66), 45), Child = root };
    }

    private void Preview()
    {
        if (_title is null || _text is null || _link is null) return;
        _pvTitle.Text = _title.Text.Trim().Length > 0 ? _title.Text : "Título da mensagem";
        _pvText.Text = _text.Text.Trim().Length > 0 ? _text.Text : "O texto aparece aqui.";
        _pvButtons.Children.Clear();
        if (ButtonText.Length == 0) return;
        foreach (var b in new[] { Mini(ButtonText, () => { }, true), Mini("Agora não", () => { }) }) { b.IsHitTestVisible = false; b.Focusable = false; b.Padding = new Thickness(12, 4, 12, 5); _pvButtons.Children.Add(b); }
    }

    private void ShowSent(List<SentMessage> items)
    {
        var root = new StackPanel();
        root.Children.Add(new TextBlock { Text = "Últimos envios", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        if (items.Count == 0) root.Children.Add(Empty("Nenhuma mensagem ainda."));
        else
        {
            var table = new Table(("Mensagem", 3), ("Por onde", 78), ("Quando", 74), ("Receberam", 78), ("Clicaram", 66), ("", 44));
            foreach (var m in items.Take(12))
            {
                bool running = m.State is "agendada" or "no ar";
                var title = Cell(m.Title);
                title.ToolTip = m.Title + "\n" + m.State;
                table.Row(new UIElement?[]
                {
                    title, Cell(m.Channel == "pc" ? "PC" : "E-mail", "MutedBrush"), m.State == "agendada" ? Cell(CentralRules.Local(m.AtMs).ToString("dd/MM HH:mm", Br), Yellow) : Cell(CentralRules.Local(m.AtMs).ToString("dd/MM", Br), "MutedBrush"),
                    Cell(m.Received.ToString()), Cell(m.Channel == "pc" ? m.Clicked.ToString() : "—"),
                    m.Channel == "pc" && running ? More(() => new[] { Item("Parar de mostrar", () => _ = DoAsync("stopMessage", new { id = m.Id }, "A mensagem parou de aparecer.")) }) : null,
                });
            }
            root.Children.Add(table);
        }
        _sent.Content = root;
    }
}
