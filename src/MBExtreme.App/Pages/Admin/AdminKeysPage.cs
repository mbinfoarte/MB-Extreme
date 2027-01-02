using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Conta › Chaves de licença: gerar chaves e cuidar das que já existem. A chave inteira só aparece na hora em que é criada.</summary>
public sealed class AdminKeysPage : AdminPageBase
{
    internal static readonly (string Key, string Title)[] Plans = { ("essencial", "Essencial"), ("gamer", "Gamer"), ("creator", "Creator"), ("tecnico", "Técnico") };
    private static readonly (int Days, string Title)[] Times = { (30, "30 dias"), (365, "1 ano") };
    private static string? s_search;

    private readonly ContentControl _list = new() { Focusable = false };
    private readonly StackPanel _made = new();
    private readonly TextBox _search, _email;
    private List<CentralKey>? _items;
    private int _plan = 1, _time, _seats, _count;

    public AdminKeysPage() : base("Chaves de licença", "Gere uma chave e mande para o cliente ativar no programa.")
    {
        var form = new StackPanel();
        form.Children.Add(new TextBlock { Text = "Gerar chave", FontSize = 15, FontWeight = FontWeights.SemiBold });
        var row = new WrapPanel();
        void Put(string label, UIElement e)
        {
            var p = new StackPanel { Margin = new Thickness(0, 8, 22, 0) };
            p.Children.Add(Muted(label, 12));
            p.Children.Add(e);
            row.Children.Add(p);
        }
        Put("Plano", Choice(Plans.Select(p => p.Title).ToArray(), _plan, i => _plan = i));
        Put("Duração", Choice(Times.Select(t => t.Title).ToArray(), _time, i => _time = i));
        Put("Computadores", Choice(new[] { "1", "3", "5", "10" }, 0, i => _seats = i));
        Put("Quantas chaves", Choice(new[] { "1", "5", "10", "20" }, 0, i => _count = i));
        form.Children.Add(row);
        (var host, _email) = Field("E-mail do cliente (opcional: já entra na conta dele)");
        _email.MaxLength = 200;
        var line = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        Button go = null!;
        go = Mini("Gerar", async () => await GenerateAsync(go), true);
        go.Padding = new Thickness(22, 8, 22, 8);
        go.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(go, Dock.Right);
        line.Children.Add(go);
        line.Children.Add(host);
        form.Children.Add(line);
        form.Children.Add(_made);
        Body.Children.Add(CardOf(form));

        (var searchHost, _search) = Field("Buscar chave, e-mail ou plano");
        searchHost.Margin = new Thickness(0, 8, 0, 8);
        _search.TextChanged += (_, _) => Render();
        Body.Children.Add(searchHost);
        Body.Children.Add(_list);
        Loaded += (_, _) => { if (s_search is { } s) { s_search = null; _search.Text = s; } };
    }

    internal static new void Open(string search) { s_search = search; MainWindow.Current?.OpenFromToast("adm-keys"); }

    protected override async Task LoadAsync()
    {
        _items = (await InviteApi.Central.CallAsync<CentralKeys>("keys")).Items;
        Render();
    }

    private async Task GenerateAsync(Button go)
    {
        string email = _email.Text.Trim();
        int quantity = new[] { 1, 5, 10, 20 }[_count], seats = new[] { 1, 3, 5, 10 }[_seats];
        if (email.Length > 0 && quantity > 1) { SetStatus("Com e-mail, gere 1 chave por vez.", "WarnBrush"); return; }
        go.IsEnabled = false;
        try
        {
            string plan = Plans[_plan].Key;
            int days = Times[_time].Days;
            object data = email.Length > 0 ? new { plan, days, seats, quantity, email } : new { plan, days, seats, quantity };
            var keys = (await InviteApi.Central.CallAsync<NewKeys>("generateKeys", data)).Keys;
            _email.Text = "";
            ShowKeys(keys, $"MB Extreme {Plans[_plan].Title}, {Times[_time].Title}");
            await ReloadAsync(quiet: true);
            SetStatus(email.Length > 0 ? "Chave criada e já na conta do cliente." : "Copie agora: depois a chave não aparece inteira de novo.", "OkBrush");
        }
        catch (LicenseNetworkException ex) { SetStatus(ex.Message, "BadBrush"); }
        finally { go.IsEnabled = true; }
    }

    private void ShowKeys(List<string> keys, string what)
    {
        _made.Children.Clear();
        string all = string.Join(Environment.NewLine, keys);
        _made.Children.Add(new TextBox { Text = all, IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 15, AcceptsReturn = true, MaxHeight = 160, Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 12, 0, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Mini("Copiar", () => { if (TryCopy(all)) SetStatus("Copiado.", "OkBrush"); }, true));
        row.Children.Add(Mini("Mandar no WhatsApp", () => Open_("https://wa.me/?text=" + Uri.EscapeDataString($"Sua chave do {what}:\n{all}\n\nNo programa, abra Conta e plano e escolha Tenho uma chave."))));
        _made.Children.Add(row);
    }

    private static void Open_(string url) => InviteApi.Open(url);

    private void Render()
    {
        if (_items is null) return;
        string q = _search.Text.Trim();
        var list = _items.Where(k => q.Length == 0 || (k.Key + " " + k.Email + " " + CentralRules.PlanTitle(k.Plan) + " " + k.Note).Contains(q, StringComparison.OrdinalIgnoreCase)).OrderByDescending(k => k.AtMs ?? 0).ToList();
        if (list.Count == 0) { _list.Content = Empty(_items.Count == 0 ? "Nenhuma chave ainda." : "Nenhuma chave com essa busca."); return; }
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var table = new Table(("Chave", 2.6), ("Plano", 100), ("Cliente", 3), ("PCs", 46), ("Criada em", 94), ("Vence em", 104), ("Situação", 96), ("", 44));
        foreach (var k in list)
        {
            var key = Cell(k.Key);
            key.FontFamily = new System.Windows.Media.FontFamily("Consolas");
            bool off = k.Status is not ("active" or "Ativa"), over = k.EndMs is { } e && e < now;
            string ends = k.EndMs is not null ? Day(k.EndMs) : k.Days > 0 ? $"{k.Days} dias" : "Sem fim";
            table.Row(new UIElement?[]
            {
                key, PlanTag(CentralRules.PlanTitle(k.Plan), k.Plan == "tecnico"), Cell(k.Email.Length > 0 ? k.Email : k.Note.Length > 0 ? k.Note : "—", "MutedBrush"), Cell(k.Seats.ToString(), "MutedBrush"),
                Cell(Day(k.AtMs), "MutedBrush"), Cell(ends, "MutedBrush"), off ? Cell(k.Status == "suspended" ? "Pausada" : "Cancelada", Red) : over ? Cell("Vencida", "MutedBrush") : k.Used ? Cell("Em uso", Green) : Cell("Não usada", Yellow),
                More(() => Menu(k, off)),
            });
        }
        _list.Content = table;
    }

    private IEnumerable<MenuItem?> Menu(CentralKey k, bool off)
    {
        yield return Item("Mais 30 dias", () => _ = DoAsync("updateLicense", new { licenseId = k.Id, addDays = 30 }, "30 dias a mais na chave."));
        yield return Item("Mais 1 ano", () => _ = DoAsync("updateLicense", new { licenseId = k.Id, addDays = 365 }, "1 ano a mais na chave."));
        yield return Item("Mudar plano", null, Plans.Where(p => p.Key != k.Plan).Select(p => Item(p.Title, () => _ = DoAsync("updateLicense", new { licenseId = k.Id, plan = p.Key }, $"A chave agora é {p.Title}."))).ToArray());
        if (off) yield return Item("Ligar de novo", () => _ = Status(k, "active", "Chave ligada de novo."));
        else
        {
            yield return Item("Pausar", () => _ = Status(k, "suspended", "Chave pausada."));
            yield return Item("Cancelar a chave", () => Cancel(k));
        }
    }

    private Task Status(CentralKey k, string status, string done) => DoAsync("setKeyStatus", new { licenseId = k.Id, status }, done);

    private async void Cancel(CentralKey k)
    {
        var dialog = new FormDialog(Window.GetWindow(this), "Cancelar esta chave?", $"{k.Key}{(k.Email.Length > 0 ? " · " + k.Email : "")}. O plano deixa de valer no PC do cliente.", "Cancelar a chave", danger: true);
        dialog.ShowDialog();
        if (dialog.Confirmed) await Status(k, "revoked", "Chave cancelada.");
    }
}
