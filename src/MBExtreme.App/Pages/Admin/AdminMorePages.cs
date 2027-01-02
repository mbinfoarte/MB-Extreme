using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Conta › Avaliações: notas e comentários dos clientes e quais aparecem no site.</summary>
public sealed class AdminFeedbackPage : AdminPageBase
{
    private readonly ContentControl _root = new() { Focusable = false };

    public AdminFeedbackPage() : base("Avaliações", "O que os clientes acharam do programa.") => Body.Children.Add(_root);

    protected override async Task LoadAsync()
    {
        var d = await InviteApi.Central.CallAsync<CentralFeedback>("feedback");
        var root = new StackPanel();
        int good = d.Items.Count(i => i.Stars >= 4);
        root.Children.Add(Kpis((d.Count == 0 ? "—" : d.Average.ToString("0.0", Br), "nota média", false), (d.Count.ToString(), d.Count == 1 ? "avaliação" : "avaliações", false), (good.ToString(), "com 4 ou 5 estrelas", false), (d.Items.Count(i => i.OnSite).ToString(), "no site", false)));
        if (d.Items.Count == 0) root.Children.Add(Empty("Nenhuma avaliação ainda."));
        else
        {
            var table = new Table(("Nota", 92), ("Comentário", 5), ("Cliente", 2.6), ("Plano", 90), ("Data", 90), ("", 130));
            foreach (var i in d.Items)
            {
                var text = new StackPanel { Margin = new Thickness(0, 4, 10, 5) };
                string tags = string.Join(", ", i.Likes.Concat(i.Issues));
                if (i.Comment.Length > 0) text.Children.Add(new TextBlock { Text = i.Comment, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
                if (tags.Length > 0) text.Children.Add(Muted(tags, 11.5));
                table.Row(new UIElement?[]
                {
                    Cell(new string('★', Math.Clamp(i.Stars, 0, 5)), i.Stars >= 4 ? Yellow : Red), text, Cell(i.Email.Length > 0 ? i.Email : "—", "MutedBrush"), Cell(CentralRules.PlanTitle(i.Plan), "MutedBrush"), Cell(Day(i.AtMs), "MutedBrush"),
                    // só vai para o site quem autorizou
                    i.Publish ? Mini(i.OnSite ? "Tirar do site" : "Pôr no site", () => _ = DoAsync("publishReview", new { id = i.Id, onSite = !i.OnSite }, i.OnSite ? "Saiu do site." : "Está no site."), !i.OnSite) : Cell("Só para você", "MutedBrush"),
                });
            }
            root.Children.Add(table);
        }
        _root.Content = root;
    }
}

/// <summary>Conta › Afiliados e Pix: pedidos de saque. Pague no banco e marque aqui como pago; recusar continua no painel do site.</summary>
public sealed class AdminAffiliatesPage : AdminPageBase
{
    private readonly ContentControl _root = new() { Focusable = false };

    public AdminAffiliatesPage() : base("Afiliados e Pix", "Pedidos de saque das comissões. Pague no seu banco e marque como pago.")
    {
        Action("Abrir no site", (_, _) => Open(AdminOnSitePage.UrlOf("affiliates")));
        Body.Children.Add(_root);
    }

    protected override async Task LoadAsync()
    {
        var items = (await InviteApi.Central.CallAsync<CentralPayouts>("payouts")).Items;
        var waiting = items.Where(i => i.Status == "Processando").ToList();
        var root = new StackPanel();
        root.Children.Add(Kpis((waiting.Count.ToString(), waiting.Count == 1 ? "esperando pagamento" : "esperando pagamento", waiting.Count > 0), (CentralRules.Money(waiting.Sum(i => i.Amount)), "a pagar", waiting.Count > 0), (CentralRules.Money(items.Where(i => i.Status == "Concluído").Sum(i => i.Amount)), "já pago", false)));
        if (items.Count == 0) root.Children.Add(Empty("Nenhum pedido de saque ainda."));
        else
        {
            var table = new Table(("Pedido em", 94), ("Afiliado", 3), ("Chave Pix", 3), ("Valor", 104), ("Situação", 110), ("", 190));
            foreach (var i in items)
            {
                bool open = i.Status == "Processando";
                var buttons = new StackPanel { Orientation = Orientation.Horizontal };
                if (open)
                {
                    buttons.Children.Add(Mini("Copiar Pix", () => { if (TryCopy(i.PixKey)) SetStatus("Chave Pix copiada.", "OkBrush"); }));
                    buttons.Children.Add(Mini("Já paguei", () => Paid(i), true));
                }
                table.Row(new UIElement?[] { Cell(Day(i.AtMs), "MutedBrush"), Cell(i.Name.Length > 0 ? i.Name : i.Email, bold: true), Cell(i.PixKey, "MutedBrush"), Cell(CentralRules.Money(i.Amount)), open ? Cell("Esperando", Yellow) : i.Status == "Concluído" ? Cell("Pago", Green) : Cell(i.Status, "MutedBrush"), buttons });
            }
            root.Children.Add(table);
        }
        _root.Content = root;
    }

    private async void Paid(CentralPayout i)
    {
        var dialog = new FormDialog(Window.GetWindow(this), $"Você já pagou {CentralRules.Money(i.Amount)}?", $"{(i.Name.Length > 0 ? i.Name : i.Email)}. Aqui só fica marcado como pago: o Pix é feito no seu banco.", "Já paguei");
        dialog.ShowDialog();
        if (dialog.Confirmed) await DoAsync("payoutPaid", new { id = i.Id }, "Marcado como pago.");
    }
}

/// <summary>Conta › Visão geral: clientes, planos, dinheiro do mês e computadores, tudo calculado com os dados do servidor.</summary>
public sealed class AdminOverviewPage : AdminPageBase
{
    private readonly ContentControl _root = new() { Focusable = false };

    public AdminOverviewPage() : base("Visão geral", "Os números do mês.", 300)
    {
        Action("Relatório completo no site", (_, _) => Open(AdminOnSitePage.UrlOf("overview")));
        Body.Children.Add(_root);
    }

    protected override async Task LoadAsync()
    {
        var customers = InviteApi.Central.CallAsync<CentralCustomers>("customers");
        var pcs = InviteApi.Central.CallAsync<CentralPcs>("computers");
        var sessions = InviteApi.Central.CallAsync<CentralSessions>("sessions");
        await Task.WhenAll(customers, pcs, sessions);
        long now = customers.Result.GeneratedAtMs;
        var all = customers.Result.Customers.Select(c => (C: c, S: CentralRules.Summarize(c, now))).ToList();
        var t = sessions.Result.Totals;
        double plans = all.Sum(x => x.S.PaidThisMonth);

        var root = new StackPanel();
        root.Children.Add(Kpis((CentralRules.Money(plans), "planos no mês", false), (CentralRules.Money(t.Paid + t.Due), "atendimentos no mês", false), (CentralRules.Money(t.Due), "a receber", t.Due > 0)));
        root.Children.Add(Kpis((all.Count.ToString(), "clientes", false), (all.Count(x => x.S.Active).ToString(), "com plano ativo", false), (pcs.Result.Items.Count.ToString(), "computadores", false), (pcs.Result.Items.Count(p => p.Online).ToString(), "online agora", false)));

        root.Children.Add(Section("Planos ativos"));
        var table = new Table(("Plano", 2), ("Mensal", 1), ("Anual", 1), ("Por chave", 1), ("Total", 1));
        foreach (var (key, title) in AdminKeysPage.Plans.OrderBy(p => p.Title, StringComparer.Create(Br, true)))
        {
            var mine = all.Where(x => x.S.Active && x.S.PlanKey == key).ToList();
            table.Row(new UIElement?[] { PlanTag(title, key == "tecnico"), Cell(mine.Count(x => x.S.Interval == "Mensal").ToString()), Cell(mine.Count(x => x.S.Interval == "Anual").ToString()), Cell(mine.Count(x => x.S.Kind == "chave").ToString()), Cell(mine.Count.ToString(), bold: true) });
        }
        root.Children.Add(table);

        root.Children.Add(Section("Cadastros mais novos"));
        var fresh = new Table(("Cliente", 3), ("E-mail", 3), ("Plano", 110), ("Desde", 96), ("", 110));
        foreach (var (c, s) in all.Where(x => x.C.CreatedAtMs is not null).OrderByDescending(x => x.C.CreatedAtMs).Take(8))
            fresh.Row(new UIElement?[] { Cell(c.Name.Length > 0 ? c.Name : c.Email, bold: true), Cell(c.Email, "MutedBrush"), PlanTag(s.Plan, s.Active && s.PlanKey == "tecnico"), Cell(Day(c.CreatedAtMs), "MutedBrush"), Mini("Ver cliente", () => AdminCustomersPage.Open(c.Uid)) });
        root.Children.Add(fresh);
        _root.Content = root;
    }
}

/// <summary>Partes que precisam de tela grande (fotos, textos longos, preços): abrem o painel do site já no lugar certo.</summary>
public sealed class AdminOnSitePage : ToolPageBase
{
    private static (string Tab, string Title, string Text) Of(string key) => key switch
    {
        "adm-sponsors" => ("sponsors", "Patrocinadores", "Anúncios e parceiros da página inicial do site."),
        "adm-games" => ("games", "Perfis de jogos", "As configurações prontas de cada jogo."),
        _ => ("settings", "Produtos e ajustes", "Preços, produtos e textos do site."),
    };

    internal static string UrlOf(string tab) => AppInfo.SiteUrl + "/admin?aba=" + tab;

    public AdminOnSitePage(string key) : base(Of(key).Title, Of(key).Text)
    {
        var (tab, title, _) = Of(key);
        var card = new StackPanel();
        card.Children.Add(Muted("Esta parte tem fotos e textos longos, por isso fica no site. Entre com a mesma conta.", 13));
        var open = SmallButton("Abrir " + title, (_, _) => Open(UrlOf(tab)), true);
        open.Padding = new Thickness(18, 9, 18, 9);
        open.Margin = new Thickness(0, 12, 0, 0);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        card.Children.Add(open);
        Body.Children.Add(CardOf(card));
    }
}
