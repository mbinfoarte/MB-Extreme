using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Conta › Atendimentos: o tempo de cada acesso, o valor, o pagamento, o recibo e o relatório do mês.</summary>
public sealed class AdminSessionsPage : AdminPageBase
{
    private readonly ContentControl _kpis = new() { Focusable = false }, _list = new() { Focusable = false };
    private readonly TextBlock _month = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 12, 0), MinWidth = 130, TextAlignment = TextAlignment.Center };
    private DateTime _at = new(DateTime.Now.Year, DateTime.Now.Month, 1);
    private CentralSessions? _data;

    public AdminSessionsPage() : base("Atendimentos", "O tempo é marcado sozinho quando você conecta e quando desconecta.", 60)
    {
        Button report = null!;
        report = Action("Relatório do mês", (_, _) => Report(report), true);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        nav.Children.Add(Mini("\u2039", () => Move(-1)));
        nav.Children.Add(_month);
        nav.Children.Add(Mini("\u203A", () => Move(1)));
        Body.Children.Add(_kpis);
        Body.Children.Add(nav);
        Body.Children.Add(_list);
        Loaded += (_, _) => AdminSessions.Changed += OnSessions;
        Unloaded += (_, _) => AdminSessions.Changed -= OnSessions;
    }

    private async void OnSessions() => await ReloadAsync(quiet: true);

    private async void Move(int months)
    {
        var next = _at.AddMonths(months);
        if (next > DateTime.Now) return;
        _at = next;
        await ReloadAsync();
    }

    protected override async Task LoadAsync()
    {
        var at = _at;
        _data = await InviteApi.Central.CallAsync<CentralSessions>("sessions", new { month = at.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) });
        Render();
    }

    private void Render()
    {
        var d = _data!;
        string title = CentralPrint.MonthTitle(d.Month);
        _month.Text = char.ToUpper(title[0], Br) + title[1..];
        var t = d.Totals;
        _kpis.Content = Kpis((CentralRules.DurationMinutes(t.Minutes), "no mês", false), (CentralRules.Money(t.Paid + t.Due), "valor do mês", false), (CentralRules.Money(t.Due), "a receber", t.Due > 0), (t.Count.ToString(), t.Count == 1 ? "atendimento" : "atendimentos", false));
        if (d.Items.Count == 0) { _list.Content = Empty("Nenhum atendimento neste mês. Conecte num cliente em Computadores e o tempo aparece aqui sozinho."); return; }
        var table = new Table(("Data", 62), ("Cliente", 3), ("Computador", 2.4), ("Início", 56), ("Fim", 56), ("Tempo", 86), ("Valor", 96), ("Pagamento", 104), ("", 104), ("", 44));
        foreach (var s in d.Items.OrderByDescending(s => s.StartedAt))
        {
            var start = CentralRules.Local(s.StartedAt);
            bool open = s.EndedAt is null;
            bool saved = s.Charge.Length > 0;
            table.Row(new UIElement?[]
            {
                Cell(start.ToString("dd/MM", Br), "MutedBrush"), Cell(s.Customer, bold: true), Cell(s.PcName), Cell(start.ToString("HH:mm", Br), "MutedBrush"),
                Cell(open ? "—" : CentralRules.Local(s.EndedAt!.Value).ToString("HH:mm", Br), "MutedBrush"), Cell(CentralRules.Duration((s.EndedAt ?? d.Now) - s.StartedAt), bold: true),
                Cell(saved ? CentralRules.Money(s.Price) : "—"),
                open ? Cell("Aberto", Red) : s.Charge == "a_receber" ? Cell("A receber", Yellow) : s.Charge == "pago" ? Cell("Pago", Green) : Cell(CentralRules.ChargeName(s.Charge), "MutedBrush"),
                open ? Mini("Encerrar", () => _ = AdminSessions.EndAsync(s.Id, s.PcName, s.Customer), true)
                    : s.Receipt > 0 ? Mini("Recibo", () => TryPrint(() => CentralPrint.Receipt(s), $"Recibo {CentralPrint.ReceiptNumber(s.Receipt)} {s.Customer}"))
                    : Mini(saved ? "Cobrar" : "Completar", () => SessionEndWindow.Open(s, d.Hourly), !saved),
                More(() => Menu(s, open)),
            }, open);
        }
        _list.Content = table;
    }

    private IEnumerable<MenuItem?> Menu(CentralSession s, bool open)
    {
        if (!open)
        {
            yield return Item("Mudar serviços e valor", () => SessionEndWindow.Open(s, _data!.Hourly));
            yield return s.Receipt > 0 && s.Charge != "pago" ? Item("Marcar como pago", () => _ = DoAsync("setCharge", new { id = s.Id, charge = "pago" }, "Marcado como pago.")) : null;
            yield return s.Charge == "pago" ? Item("Voltar para a receber", () => _ = DoAsync("setCharge", new { id = s.Id, charge = "a_receber" }, "Voltou para a receber.")) : null;
            yield return s.Charge.Length > 0 ? Item("Mandar no WhatsApp", () => Open("https://wa.me/?text=" + Uri.EscapeDataString(CentralRules.SessionText(s)))) : null;
        }
        yield return Item("Apagar", () => Delete(s));
    }

    private async void Delete(CentralSession s)
    {
        var dialog = new FormDialog(Window.GetWindow(this), "Apagar este atendimento?", $"{s.Customer} · {s.PcName}. O tempo e o valor somem do mês.", "Apagar", danger: true);
        dialog.ShowDialog();
        if (dialog.Confirmed) await DoAsync("deleteSession", new { id = s.Id }, "Atendimento apagado.");
    }

    /// <summary>Todos os clientes ou só um (para mandar o fechamento do mês para a empresa).</summary>
    private void Report(Button at)
    {
        if (_data is not { } d || d.Items.All(s => s.EndedAt is null)) { SetStatus("Não há atendimentos encerrados neste mês.", "WarnBrush"); return; }
        var items = new List<MenuItem?> { Item("Todos os clientes", () => TryPrint(() => CentralPrint.Month(d), "Relatório " + d.Month)) };
        items.AddRange(d.Items.Where(s => s.EndedAt is not null).Select(s => s.Customer).Distinct().OrderBy(n => n, StringComparer.Create(Br, true))
            .Select(n => (MenuItem?)Item(n, () => TryPrint(() => CentralPrint.Month(d, n), $"Relatório {d.Month} {n}"))));
        OpenMenu(at, items);
    }
}
