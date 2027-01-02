using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Conta › Clientes: quem tem conta, o plano, quando vence, os computadores e o que dá para fazer por cada um.</summary>
public sealed class AdminCustomersPage : AdminPageBase
{
    private static string? s_wanted;   // cliente pedido por outra tela

    private readonly ContentControl _kpis = new() { Focusable = false }, _card = new() { Focusable = false }, _list = new() { Focusable = false };
    private readonly Filters _filters;
    private readonly TextBox _search;
    private List<(CentralCustomer C, CustomerSummary S)>? _items;
    private CentralPcs? _pcs;
    private string? _selected;
    private long _now;

    public AdminCustomersPage() : base("Clientes", "Contas, planos e computadores.", 300)
    {
        (var host, _search) = Field("Buscar nome, e-mail, chave ou PC");
        _search.TextChanged += (_, _) => Render();
        _filters = new Filters("todos", Render, ("todos", "Todos"), ("ativos", "Ativos"), ("gratis", "Grátis"), ("vencendo", "Vencendo"));
        Body.Children.Add(_kpis);
        Body.Children.Add(Bar(host, _filters));
        Body.Children.Add(_card);
        Body.Children.Add(_list);
        Loaded += (_, _) => Wanted();
    }

    /// <summary>Abre a tela já no cliente.</summary>
    internal static new void Open(string uid) { s_wanted = uid; MainWindow.Current?.OpenFromToast("adm-customers"); }

    private void Wanted()
    {
        if (s_wanted is null || _items is null) return;
        _selected = s_wanted;
        s_wanted = null;
        _search.Text = "";
        _filters.Set("todos");
        Render();
    }

    protected override async Task LoadAsync()
    {
        var customers = InviteApi.Central.CallAsync<CentralCustomers>("customers");
        var pcs = InviteApi.Central.CallAsync<CentralPcs>("computers");
        await Task.WhenAll(customers, pcs);
        _now = customers.Result.GeneratedAtMs;
        _pcs = pcs.Result;
        _items = customers.Result.Customers.Select(c => (c, CentralRules.Summarize(c, _now))).OrderBy(x => x.c.Name.Length > 0 ? x.c.Name : x.c.Email, StringComparer.Create(Br, true)).ToList();
        Render();
        Wanted();
    }

    private static string NameOf(CentralCustomer c) => c.Name.Length > 0 ? c.Name : c.Email;

    private void Render()
    {
        if (_items is not { } all) return;
        var today = CentralRules.Local(_now).Date;
        int active = all.Count(x => x.S.Active);
        int ending = all.Count(x => x.S.Active && x.S.EndMs is { } e && e >= _now && CentralRules.Local(e) is var d && d.Year == today.Year && d.Month == today.Month);
        int fresh = all.Count(x => x.C.CreatedAtMs is { } c && CentralRules.Local(c).Date == today);
        _kpis.Content = Kpis((all.Count.ToString(), all.Count == 1 ? "cliente" : "clientes", false), (active.ToString(), "com plano ativo", false), (ending.ToString(), "vencem este mês", ending > 0), (fresh.ToString(), "cadastro hoje", false));
        _filters.Text("todos", $"Todos ({all.Count})");
        _filters.Text("ativos", $"Ativos ({active})");
        _filters.Text("gratis", $"Grátis ({all.Count(x => !x.S.Active)})");
        _filters.Text("vencendo", $"Vencendo ({all.Count(x => x.S.Expiring)})");

        string q = _search.Text.Trim();
        bool Has(string? t) => t?.Contains(q, StringComparison.OrdinalIgnoreCase) == true;
        var list = all.Where(x => _filters.Value switch { "ativos" => x.S.Active, "gratis" => !x.S.Active, "vencendo" => x.S.Expiring, _ => true })
            .Where(x => q.Length == 0 || Has(x.C.Name) || Has(x.C.Email) || Has(x.C.Phone) || x.C.Licenses.Any(l => Has(l.KeyMasked)) || x.C.Devices.Any(d => Has(d.Name))).ToList();

        var sel = all.FirstOrDefault(x => x.C.Uid == _selected);
        _card.Content = sel.C is null ? null : Card(sel.C, sel.S);
        if (list.Count == 0) { _list.Content = Empty("Nenhum cliente com essa busca ou filtro."); return; }
        var table = new Table(("Cliente", 3), ("E-mail", 3.4), ("Plano", 110), ("Cobrança", 84), ("Vence em", 94), ("PCs", 46), ("", 104), ("", 44));
        foreach (var (c, s) in list)
        {
            string id = c.Uid;
            var wa = Mini("WhatsApp", () => WhatsApp(c));
            wa.IsEnabled = CentralRules.WhatsApp(c.Phone, "") is not null;
            table.Row(new UIElement?[]
            {
                Cell(NameOf(c), bold: true), Cell(c.Email, "MutedBrush"), PlanTag(s.Plan, s.Active && s.PlanKey == "tecnico"), Cell(s.Interval.Length > 0 ? s.Interval : "—", "MutedBrush"),
                s.Expiring ? Cell(Day(s.EndMs), Yellow) : Cell(s.EndMs is null && s.Active ? "Sem fim" : Day(s.EndMs), "MutedBrush"),
                Cell(c.Devices.Count(d => d.Active).ToString(), "MutedBrush"), wa, More(() => Menu(c, s)),
            }, c.Uid == _selected, () => { _selected = _selected == id ? null : id; Render(); });
        }
        _list.Content = table;
    }

    private Border Card(CentralCustomer c, CustomerSummary s)
    {
        var pcs = _pcs!.Items.Where(p => p.Uid == c.Uid).OrderByDescending(p => p.Online).ThenBy(p => p.PcName).ToList();
        var root = new StackPanel();
        var head = new DockPanel();
        var close = Mini("Fechar", () => { _selected = null; Render(); });
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = NameOf(c), FontSize = 16, FontWeight = FontWeights.SemiBold });
        root.Children.Add(head);
        void Info(string label, string value)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var l = Muted(label, 12.5);
            l.Width = 130;
            row.Children.Add(l);
            row.Children.Add(new TextBlock { Text = value, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
            root.Children.Add(row);
        }
        Info("E-mail", c.Email);
        if (c.Phone is { Length: > 0 } phone) Info("WhatsApp", phone);
        Info("Plano", s.Plan + (s.Interval.Length > 0 ? " · " + s.Interval : "") + (s.EndMs is not null ? " · até " + Day(s.EndMs) : ""));
        if (s.Paid > 0) Info("Já pagou", CentralRules.Money(s.Paid));
        if (c.CreatedAtMs is not null) Info("Cliente desde", Day(c.CreatedAtMs));
        if (pcs.Count == 0 && c.Devices.Count > 0) Info("Computador", string.Join(", ", c.Devices.Select(d => d.Name)));
        foreach (var p in pcs) Info("Computador", $"{p.PcName} · {(p.Online ? "online" : Ago(p.LastSeen, _pcs.Now))}" + (CentralRules.Parts(p.Cpu, p.Gpu) is { Length: > 0 } parts ? " · " + parts : ""));
        if (pcs.Count == 0 && c.Devices.Count == 0) Info("Computador", "Ainda não abriu o programa");

        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var online = pcs.FirstOrDefault(p => p.Online && p.RustdeskId.Length > 0);
        var connect = Mini("Conectar", async () =>
        {
            var (text, brush) = await AdminSessions.ConnectAsync(online!, _pcs.Groups.FirstOrDefault(g => g.Devices.Contains(online!.DeviceId))?.Name ?? "");
            SetStatus(text, brush);
        }, true);
        connect.IsEnabled = online is not null;
        buttons.Children.Add(connect);
        buttons.Children.Add(Mini("Mudar plano", () => ChangePlan(c, s)));
        if (s.Target is not null) buttons.Children.Add(Mini("Ver chave", () => AdminKeysPage.Open(c.Email)));
        if (CentralRules.WhatsApp(c.Phone, "") is not null) buttons.Children.Add(Mini("WhatsApp", () => WhatsApp(c)));
        foreach (Button b in buttons.Children) b.Padding = new Thickness(14, 6, 14, 6);
        root.Children.Add(buttons);
        return CardOf(root);
    }

    private IEnumerable<MenuItem?> Menu(CentralCustomer c, CustomerSummary s)
    {
        yield return Item("Copiar o e-mail", () => { if (TryCopy(c.Email)) SetStatus("E-mail copiado.", "OkBrush"); });
        yield return Item("Mandar mensagem", () => AdminMessagesPage.Open("cliente", c.Uid, NameOf(c)));
        yield return Item("Mudar plano", () => ChangePlan(c, s));
        yield return s.Target is not null ? Item("Ver chave", () => AdminKeysPage.Open(c.Email)) : null;
    }

    private static void WhatsApp(CentralCustomer c)
    {
        string first = c.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (CentralRules.WhatsApp(c.Phone, $"Olá{(first.Length > 0 ? ", " + first : "")}! Aqui é da MB InfoArte.") is { } url) Open_(url);
    }

    private static void Open_(string url) => InviteApi.Open(url);

    /// <summary>Com chave: troca o plano ou soma dias. Sem chave: cria uma já na conta do cliente. A assinatura paga não muda aqui.</summary>
    private async void ChangePlan(CentralCustomer c, CustomerSummary s)
    {
        var key = s.Target is { IsTrial: false } t ? t : null;
        var dialog = new FormDialog(Window.GetWindow(this), "Mudar plano de " + NameOf(c),
            s.Kind == "assinante" ? "Este cliente paga a assinatura. Aqui você dá uma chave extra; a cobrança dele continua igual." : key is null ? "Cria uma chave e já coloca na conta do cliente." : "Muda a chave que o cliente já usa.", "Guardar");
        int at = Math.Max(0, Array.FindIndex(AdminKeysPage.Plans, p => p.Key == s.PlanKey));
        var plan = dialog.Choice("Plano", AdminKeysPage.Plans.Select(p => p.Title).ToArray(), at);
        string[] times = key is null ? new[] { "30 dias", "1 ano" } : new[] { "Não mudar o prazo", "Mais 30 dias", "Mais 1 ano" };
        var time = dialog.Choice("Duração", times, 0);
        dialog.ShowDialog();
        if (!dialog.Confirmed) return;
        string p = AdminKeysPage.Plans[plan()].Key;
        if (key is null) { await DoAsync("generateKeys", new { plan = p, days = time() == 0 ? 30 : 365, seats = 1, quantity = 1, email = c.Email }, "Plano liberado na conta do cliente."); return; }
        int days = time() switch { 1 => 30, 2 => 365, _ => 0 };
        if (days == 0 && p == key.Plan) { SetStatus("Nada mudou."); return; }
        await DoAsync("updateLicense", days > 0 ? new { licenseId = key.Id, plan = p, addDays = days } : new { licenseId = key.Id, plan = p }, "Plano do cliente mudado.");
    }
}
