using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>"Atendimento encerrado": tempo, o que foi feito, valor por hora, total e o que fazer (recibo, WhatsApp ou não cobrar).</summary>
internal sealed class SessionEndWindow : Window
{
    private static readonly string[] Services = { "Backup", "Drivers", "Formatação", "Impressora", "Limpeza", "Programas", "Rede", "Vírus" };

    private readonly CentralSession _session;
    private readonly HashSet<string> _done;
    private readonly TextBox _hourly, _total, _other, _notes;
    private readonly TextBlock _status = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
    private bool _paid, _typing, _totalEdited;

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    public static void Open(CentralSession session, double hourly)
    {
        var w = new SessionEndWindow(session, session.Hourly > 0 ? session.Hourly : hourly);
        if (MainWindow.Current is { IsVisible: true } main) { w.Owner = main; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        w.Show();
        w.Activate();
    }

    private SessionEndWindow(CentralSession s, double hourly)
    {
        _session = s;
        _done = s.Items.ToHashSet();
        _paid = s.Charge == "pago";
        long end = s.EndedAt ?? s.StartedAt;
        Title = "Atendimento encerrado";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Res("BgBrush");
        Foreground = Res("TextBrush");
        FontFamily = new FontFamily("Segoe UI");

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 22) };
        root.Children.Add(new TextBlock { Text = "Atendimento encerrado", FontSize = 18, FontWeight = FontWeights.SemiBold });
        root.Children.Add(new TextBlock { Text = CentralRules.Duration(end - s.StartedAt), FontSize = 36, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(InviteApi.Yellow) });
        root.Children.Add(new TextBlock
        {
            Text = string.Join(" · ", new[] { s.PcName, s.Customer == s.PcName ? "" : s.Customer, $"das {CentralRules.Local(s.StartedAt):HH:mm} às {CentralRules.Local(end):HH:mm}" }.Where(t => t.Length > 0)),
            FontSize = 13, Foreground = Res("MutedBrush"), TextWrapping = TextWrapping.Wrap,
        });

        root.Children.Add(Label("O que foi feito"));
        var chips = new WrapPanel();
        foreach (string name in Services.Concat(s.Items.Except(Services)))
        {
            string n = name;
            var chip = InviteApi.Chip(n, on => { if (on) _done.Add(n); else _done.Remove(n); });
            chip.IsChecked = _done.Contains(n);
            chips.Children.Add(chip);
        }
        root.Children.Add(chips);
        _other = Box("", "Outro serviço");
        root.Children.Add(Label("Outro (opcional)"));
        root.Children.Add(_other);
        root.Children.Add(Label("Observação para o cliente (opcional)"));
        _notes = Box(s.Notes, "Observação");
        _notes.MaxLength = 1000;
        root.Children.Add(_notes);

        _hourly = Box(hourly > 0 ? hourly.ToString("0.00", new System.Globalization.CultureInfo("pt-BR")) : "", "Valor por hora");
        _total = Box("", "Total");
        _totalEdited = s.Price > 0 && Math.Abs(s.Price - CentralRules.Price(end - s.StartedAt, hourly)) > 0.005;
        if (_totalEdited) _total.Text = s.Price.ToString("0.00", new System.Globalization.CultureInfo("pt-BR"));
        else FillTotal();
        _hourly.TextChanged += (_, _) => { _totalEdited = false; FillTotal(); };
        _total.TextChanged += (_, _) => { if (!_typing) _totalEdited = true; };
        var money = new Grid();
        for (int i = 0; i < 3; i++) money.ColumnDefinitions.Add(new ColumnDefinition());
        void Put(int col, string label, UIElement e)
        {
            var p = new StackPanel { Margin = new Thickness(0, 0, col < 2 ? 10 : 0, 0) };
            p.Children.Add(Label(label));
            p.Children.Add(e);
            Grid.SetColumn(p, col);
            money.Children.Add(p);
        }
        Put(0, "Valor por hora (R$)", _hourly);
        Put(1, "Total (R$)", _total);
        var paid = new CheckBox { Content = new TextBlock { Text = "Já foi pago", FontSize = 13, Margin = new Thickness(6, 1, 0, 0) }, IsChecked = _paid, Foreground = Res("TextBrush"), Margin = new Thickness(0, 9, 0, 0) };
        paid.Click += (_, _) => _paid = paid.IsChecked == true;
        Put(2, "Pagamento", paid);
        root.Children.Add(money);

        _buttons.Children.Add(Btn("Gerar recibo", true, async () =>
        {
            if (await SaveAsync(_paid ? "pago" : "a_receber") is not { } saved) return;
            try { AdminPrint.Open(CentralPrint.Receipt(saved), $"Recibo {CentralPrint.ReceiptNumber(saved.Receipt)} {saved.Customer}"); Close(); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { Say("Guardado, mas o recibo não abriu: " + ex.Message, "WarnBrush"); }
        }));
        _buttons.Children.Add(Btn("Mandar no WhatsApp", false, async () =>
        {
            if (await SaveAsync(_paid ? "pago" : "a_receber") is not { } saved) return;
            InviteApi.Open("https://wa.me/?text=" + Uri.EscapeDataString(CentralRules.SessionText(saved)));
            Close();
        }));
        _buttons.Children.Add(Btn("Não cobrar", false, async () => { if (await SaveAsync("nao_cobrar") is not null) Close(); }));
        root.Children.Add(_buttons);
        root.Children.Add(_status);
        Content = root;
    }

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 12.5, Foreground = Res("MutedBrush"), Margin = new Thickness(0, 12, 0, 5) };

    private static TextBox Box(string text, string name)
    {
        var b = new TextBox { Text = text, FontSize = 13.5, Padding = new Thickness(12, 7, 12, 7), MaxLength = 120 };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    private Button Btn(string text, bool primary, Func<Task> click)
    {
        var b = InviteApi.Button(text, primary);
        b.Padding = new Thickness(16, 8, 16, 8);
        b.Click += async (_, _) =>
        {
            _buttons.IsEnabled = false;
            try { await click(); }
            finally { _buttons.IsEnabled = true; }
        };
        return b;
    }

    private long Length => (_session.EndedAt ?? _session.StartedAt) - _session.StartedAt;

    private void FillTotal()
    {
        _typing = true;
        _total.Text = CentralRules.Price(Length, CentralRules.ParseMoney(_hourly.Text) ?? 0).ToString("0.00", new System.Globalization.CultureInfo("pt-BR"));
        _typing = false;
    }

    private void Say(string text, string brush) { _status.Text = text; _status.Foreground = Res(brush); }

    /// <summary>Guarda no servidor e devolve o atendimento pronto para o recibo. Null se algo estiver errado.</summary>
    private async Task<CentralSession?> SaveAsync(string charge)
    {
        if (CentralRules.ParseMoney(_hourly.Text) is not { } hourly || CentralRules.ParseMoney(_total.Text) is not { } total) { Say("Confira os valores: use só números, como 120,00.", "WarnBrush"); return null; }
        if (hourly > 10_000 || total > 100_000) { Say("O valor está alto demais. Confira.", "WarnBrush"); return null; }
        var items = Services.Concat(_done.Except(Services)).Where(_done.Contains).ToList();
        if (_other.Text.Trim() is { Length: > 0 } other && !items.Contains(other)) items.Add(other);
        object data = _totalEdited ? new { id = _session.Id, items, notes = _notes.Text.Trim(), hourly, price = total, charge } : new { id = _session.Id, items, notes = _notes.Text.Trim(), hourly, charge };
        try
        {
            var saved = await InviteApi.Central.CallAsync<SessionSaved>("saveSession", data);
            AdminSessions.Refresh();
            return _session with { Items = items, Notes = _notes.Text.Trim(), Hourly = hourly, Price = saved.Price, Receipt = saved.Receipt, Charge = charge };
        }
        catch (LicenseNetworkException ex) { Say(ex.Message, "BadBrush"); return null; }
    }
}

/// <summary>Guarda recibos e relatórios em Documentos › MB Extreme › Recibos e abre no navegador, para imprimir ou salvar em PDF.</summary>
internal static class AdminPrint
{
    public static void Open(string html, string name)
    {
        string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MB Extreme", "Recibos");
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, string.Concat(name.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)) + ".html");
        System.IO.File.WriteAllText(file, html, new System.Text.UTF8Encoding(true));
        InviteApi.Open(file);
    }
}
