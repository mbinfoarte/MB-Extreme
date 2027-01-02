using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MBExtreme.Core.Licensing;

/// <summary>Um computador na Central do administrador (com ou sem conta). Nunca traz senha.</summary>
public sealed record CentralPc(string DeviceId, string Uid, bool Account, string Name, string Email, string RustdeskId, string PcName, string Os, string Cpu, string Gpu,
    string Plan, string PlanStatus, long LastSeen, long OnlineSince, bool Online, long? HelpAt, bool InSession, bool SessionToday)
{
    /// <summary>Pediu ajuda e está com o programa aberto.</summary>
    public bool Asking => Online && HelpAt is not null && !InSession;
}

public sealed record CentralGroup(string Id, string Name, List<string> Devices);
public sealed record CentralPcs(List<CentralPc> Items, long Now, List<CentralGroup> Groups);

public sealed record CentralSession(string Id, string DeviceId, string PcName, string Name, string Email, string Group, long StartedAt, long? EndedAt,
    List<string> Items, string Notes, double Hourly, double Price, string Charge, int Receipt)
{
    /// <summary>Para quem foi o serviço: o grupo (empresa), a pessoa ou o computador.</summary>
    public string Customer => Group.Length > 0 ? Group : Name.Length > 0 ? Name : Email.Length > 0 ? Email : PcName;
}

public sealed record CentralTotals(int Count, int Minutes, double Paid, double Due);
public sealed record CentralSessions(string Month, List<CentralSession> Items, CentralTotals Totals, double Hourly, long Now);
public sealed record SessionStarted(string Id, long StartedAt);
public sealed record SessionStopped(long StartedAt, long EndedAt);
public sealed record SessionSaved(int Receipt, double Price);

public sealed record CentralNotice(string Id, string Kind, string Title, string Text, string Uid, string DeviceId, long AtMs);
public sealed record CentralNotices(List<CentralNotice> Items, long SeenAt, long Now);
public sealed record CentralPulse(List<CentralNotice> Items, int Unread, long Now);

public sealed record CustomerSub(string Status, string? Plan, string? Interval, double TotalPaidBrl, double RefundedBrl, double? LastPaidBrl, long? CurrentPeriodEndMs, long? LastPaidAtMs, bool CancelAtPeriodEnd);
public sealed record CustomerKey(string Id, string ProductId, string KeyMasked, string? Plan, bool IsTrial, string Status, int Seats, long? ExpiresAtMs);
public sealed record CustomerDevice(string Id, string Name, bool Active, string Cpu, string Gpu, string AppVersion, long? LastSeenMs);
public sealed record CentralCustomer(string Uid, string Name, string Email, string? Phone, long? CreatedAtMs, List<CustomerSub> Subscriptions, List<CustomerKey> Licenses, List<CustomerDevice> Devices);
public sealed record CentralCustomers(List<CentralCustomer> Customers, long GeneratedAtMs);

public sealed record CentralKey(string Id, string Key, string Plan, bool Trial, string Email, string Note, string Status, int Seats, int Days, long? EndMs, bool Used, long? AtMs);
public sealed record CentralKeys(List<CentralKey> Items);
public sealed record NewKeys(List<string> Keys);

public sealed record ReachPerson(string Name, string Hello, string Phone);
public sealed record CentralReach(int Pcs, int Email, List<ReachPerson> Whatsapp);
public sealed record SentMessage(string Id, string Channel, string Title, string Audience, long AtMs, int Received, int Clicked, int Total, string State);
public sealed record SentMessages(List<SentMessage> Items);

public sealed record CentralFeedback(int Count, double Average, List<int> Distribution, List<FeedbackItem> Items);
public sealed record FeedbackItem(string Id, bool Publish, bool OnSite, int Stars, List<string> Likes, List<string> Issues, string Comment, string Version, string Plan, long? AtMs, string Email);
public sealed record CentralPayout(string Id, string Name, string Email, double Amount, string PixKey, string Status, long? AtMs);
public sealed record CentralPayouts(List<CentralPayout> Items);
public sealed record CentralOk(bool Ok);

/// <summary>A conta deste PC não é de administrador.</summary>
public sealed class NotAdminException() : LicenseNetworkException("Só a conta de administrador usa esta tela.");

/// <summary>Central do administrador no servidor. Cada chamada leva a licença deste PC e o servidor confere se a conta é de administrador.</summary>
public sealed class CentralClient(HttpClient http, string baseUrl, string license, string deviceId)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _url = baseUrl.TrimEnd('/') + "/v1/admin/central";

    public async Task<T> CallAsync<T>(string action, object? data = null, CancellationToken token = default)
    {
        HttpResponseMessage r;
        try { r = await http.PostAsJsonAsync(_url, new { license, deviceId, action, data = data ?? new { } }, Json, token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !token.IsCancellationRequested)
        {
            throw new LicenseNetworkException("Sem conexão com o servidor.", ex);
        }
        using (r)
        {
            if (r.StatusCode is HttpStatusCode.Forbidden) throw new NotAdminException();
            if (!r.IsSuccessStatusCode) throw new LicenseNetworkException(await InviteClient.MessageOf(r, token).ConfigureAwait(false));
            try { return await r.Content.ReadFromJsonAsync<T>(Json, token).ConfigureAwait(false) ?? throw new LicenseNetworkException("Resposta vazia do servidor."); }
            catch (JsonException ex) { throw new LicenseNetworkException("O servidor respondeu de um jeito inesperado.", ex); }
        }
    }

    public Task DoAsync(string action, object? data = null, CancellationToken token = default) => CallAsync<JsonElement>(action, data, token);
}

/// <summary>Uma parte da lista de computadores: uma pasta (grupo) ou uma seção fixa.</summary>
public sealed record PcSection(CentralGroup? Group, string Title, IReadOnlyList<CentralPc> Items);

/// <summary>Resumo de um cliente: o que ele tem hoje (a mesma conta do painel do site).</summary>
public sealed record CustomerSummary(string Kind, string Plan, string PlanKey, string Interval, long? EndMs, double Paid, double PaidThisMonth, int Seats, CustomerKey? Target, bool Expiring)
{
    /// <summary>Tem plano pago ou chave valendo.</summary>
    public bool Active => Kind is "assinante" or "chave";
}

/// <summary>Regras das telas da Central: ordem das listas, textos, valores e recibo. Sem tela e sem internet, para poder testar.</summary>
public static class CentralRules
{
    private static readonly CultureInfo Br = new("pt-BR");
    private static readonly StringComparer Names = StringComparer.Create(Br, ignoreCase: true);

    public static string Money(double value) => "R$ " + value.ToString("N2", Br);

    /// <summary>Lê "120", "120,50", "R$ 1.200,00". Null se não for um valor.</summary>
    public static double? ParseMoney(string? text)
    {
        string t = (text ?? "").Replace("R$", "").Trim();
        if (t.Length == 0) return 0;
        // ponto só é milhar quando vem com três casas ("1.200"); "120.50" vale como 120,50
        if (!t.Contains(',') && t.Count(c => c == '.') == 1 && t.Length - t.IndexOf('.') != 4) t = t.Replace('.', ',');
        return double.TryParse(t, NumberStyles.Number, Br, out double v) && v >= 0 ? v : null;
    }

    /// <summary>"1h 24min", "30 min".</summary>
    public static string Duration(long ms) => DurationMinutes((int)Math.Max(0, Math.Round(ms / 60_000.0, MidpointRounding.AwayFromZero)));

    public static string DurationMinutes(int min) => min < 60 ? $"{min} min" : min % 60 == 0 ? $"{min / 60}h" : $"{min / 60}h {min % 60:00}min";

    /// <summary>Valor pelos minutos certos (a mesma conta do servidor).</summary>
    public static double Price(long ms, double hourly) =>
        Math.Round(Math.Max(0, Math.Round(ms / 60_000.0, MidpointRounding.AwayFromZero)) * hourly / 60 * 100, MidpointRounding.AwayFromZero) / 100;

    public static string PlanName(string plan, string status) => status == "trialing" ? "Teste" : PlanTitle(plan);

    public static string PlanTitle(string? plan) => plan switch
    {
        "essencial" => "Essencial", "gamer" => "Gamer", "creator" => "Creator", "tecnico" => "Técnico", "free" or null or "" => "Grátis", _ => plan,
    };

    public static string ChargeName(string charge) => charge switch { "pago" => "Pago", "a_receber" => "A receber", "nao_cobrar" => "Não cobrado", _ => "Sem valor" };

    public static DateTime Local(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;

    /// <summary>"i5-12400 · UHD 730": tira as marcas e sobras do nome completo das peças.</summary>
    public static string Parts(string cpu, string gpu)
    {
        cpu = System.Text.RegularExpressions.Regex.Replace(cpu, @"\b(Six|Eight|Quad|Twelve|Sixteen|\d+)[- ]Core\b|^\d+th Gen\s+", "");
        string c = Short(cpu, "Intel(R)", "Core(TM)", "Ultra(TM)", "(R)", "(TM)", "Intel", "AMD", "Core", "CPU", "Processor", "with Radeon Graphics");
        int at = c.IndexOf('@');
        if (at > 0) c = c[..at].Trim();
        string g = Short(gpu, "NVIDIA", "GeForce", "AMD", "Intel(R)", "(R)", "(TM)", "Graphics", "Intel", "Series");
        return string.Join(" · ", new[] { c, g }.Where(s => s.Length > 0));
    }

    private static string Short(string text, params string[] remove)
    {
        foreach (string r in remove) text = text.Replace(r, "", StringComparison.OrdinalIgnoreCase);
        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Plain(string text) => new(text.Where(c => !char.IsWhiteSpace(c)).Select(char.ToLowerInvariant).ToArray());

    /// <summary>
    /// A lista em partes: primeiro as pastas em ordem alfabética, depois os com conta e os sem conta que não estão em pasta.
    /// Dentro de cada parte, quem pediu ajuda vem antes, na ordem do pedido; o resto em ordem alfabética.
    /// </summary>
    public static IReadOnlyList<PcSection> Sections(CentralPcs data, string filter, string query)
    {
        string q = Plain(query);
        bool Fits(CentralPc p, string group) =>
            (filter switch { "online" => p.Online, "ajuda" => p.Asking, "atendimento" => p.InSession, _ => true })
            && (q.Length == 0 || Plain(p.Name + p.Email + p.PcName + p.RustdeskId + group).Contains(q));
        static List<CentralPc> Sort(IEnumerable<CentralPc> list) => list
            .OrderByDescending(p => p.Asking).ThenBy(p => p.Asking ? p.HelpAt!.Value : 0).ThenBy(p => p.PcName, Names).ToList();

        var sections = new List<PcSection>();
        var inGroup = new HashSet<string>();
        foreach (var g in data.Groups.OrderBy(g => g.Name, Names))
        {
            var devices = g.Devices.ToHashSet();
            inGroup.UnionWith(devices);
            var items = Sort(data.Items.Where(p => devices.Contains(p.DeviceId) && Fits(p, g.Name)));
            if (items.Count > 0 || (filter == "todos" && q.Length == 0)) sections.Add(new(g, g.Name, items));
        }
        var rest = data.Items.Where(p => !inGroup.Contains(p.DeviceId) && Fits(p, "")).ToList();
        foreach (var (title, account) in new[] { ("Com conta", true), ("Sem conta · plano grátis", false) })
            if (Sort(rest.Where(p => p.Account == account)) is { Count: > 0 } items) sections.Add(new(null, title, items));
        return sections;
    }

    private static readonly string[] Live = { "active", "trialing", "past_due" };

    public static CustomerSummary Summarize(CentralCustomer c, long now)
    {
        var sub = c.Subscriptions.OrderByDescending(s => s.CurrentPeriodEndMs ?? 0).FirstOrDefault();
        var active = sub is not null && Live.Contains(sub.Status) ? sub : null;
        var keys = c.Licenses.Where(l => l.ProductId is "mb-extreme" or "").ToList();
        var paidKeys = keys.Where(l => !l.IsTrial && l.Status is "active" or "Ativa" && (l.ExpiresAtMs is null || l.ExpiresAtMs > now)).ToList();
        var trial = keys.FirstOrDefault(l => l.IsTrial);
        bool trialOn = trial?.ExpiresAtMs > now;

        string kind, plan, planKey = "free", interval = "";
        long? end = null;
        if (active is not null)
        {
            (kind, planKey, end) = ("assinante", active.Plan ?? "", active.CurrentPeriodEndMs);
            plan = active.Plan is null ? "Assinatura" : PlanTitle(active.Plan);
            interval = active.Interval == "year" ? "Anual" : active.Interval == "month" ? "Mensal" : "";
        }
        else if (paidKeys.Count > 0) { kind = "chave"; planKey = paidKeys[0].Plan ?? "gamer"; plan = PlanTitle(planKey); end = paidKeys[0].ExpiresAtMs; interval = "Cortesia"; }
        else if (trialOn) { kind = "teste"; plan = "Teste"; planKey = "gamer"; end = trial!.ExpiresAtMs; }
        else if (sub is not null || keys.Count > 0) { kind = "vencido"; plan = trial is not null && sub is null && keys.All(k => k.IsTrial) ? "Teste usado" : "Vencido"; }
        else { kind = "gratis"; plan = "Grátis"; }

        var month = Local(now);
        long monthStart = new DateTimeOffset(new DateTime(month.Year, month.Month, 1, 0, 0, 0, DateTimeKind.Local)).ToUnixTimeMilliseconds();
        double days = end is { } e ? Math.Ceiling((e - now) / 864e5) : -1;
        return new(kind, plan, planKey, interval, end,
            c.Subscriptions.Sum(s => s.TotalPaidBrl - s.RefundedBrl), c.Subscriptions.Sum(s => (s.LastPaidAtMs ?? 0) >= monthStart ? s.LastPaidBrl ?? 0 : 0),
            active is not null || paidKeys.Count == 0 ? 1 : paidKeys.Max(k => k.Seats),
            paidKeys.FirstOrDefault() ?? (trialOn ? trial : null) ?? keys.Where(k => !k.IsTrial).OrderByDescending(k => k.ExpiresAtMs ?? 0).FirstOrDefault() ?? trial,
            kind is "assinante" or "chave" or "teste" && days is >= 0 and <= 7);
    }

    /// <summary>Link do WhatsApp com a mensagem pronta. Null se o telefone não servir.</summary>
    public static string? WhatsApp(string? phone, string text)
    {
        string d = new((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        return d.Length < 10 ? null : $"https://wa.me/{(d.Length <= 11 ? "55" + d : d)}?text={Uri.EscapeDataString(text)}";
    }

    public static string SessionText(CentralSession s)
    {
        var sb = new StringBuilder("*MB InfoArte*\nAtendimento remoto concluído.\n\n");
        sb.Append("Computador: ").Append(s.PcName).Append('\n');
        sb.Append("Data: ").Append(Local(s.StartedAt).ToString("dd/MM/yyyy", Br)).Append('\n');
        if (s.EndedAt is { } end)
            sb.Append("Tempo: ").Append(Duration(end - s.StartedAt)).Append(" (").Append(Local(s.StartedAt).ToString("HH:mm", Br)).Append(" às ").Append(Local(end).ToString("HH:mm", Br)).Append(")\n");
        if (s.Items.Count > 0) sb.Append("Serviços: ").Append(string.Join(", ", s.Items)).Append('\n');
        if (s.Notes.Length > 0) sb.Append("Observação: ").Append(s.Notes).Append('\n');
        if (s.Charge != "nao_cobrar" && s.Price > 0) sb.Append("Total: ").Append(Money(s.Price)).Append('\n');
        return sb.ToString().TrimEnd();
    }
}

/// <summary>Recibo de um atendimento e relatório do mês, em página para imprimir ou salvar em PDF.</summary>
public static class CentralPrint
{
    private static readonly CultureInfo Br = new("pt-BR");
    private static string E(string text) => WebUtility.HtmlEncode(text);

    private const string Css = "*{box-sizing:border-box}body{font:15px/1.5 'Segoe UI',Arial,sans-serif;color:#111;max-width:760px;margin:32px auto;padding:0 24px}" +
        "header{display:flex;gap:16px;align-items:center;border-bottom:3px solid #FFC400;padding-bottom:18px;margin-bottom:8px}" +
        ".mb{width:56px;height:56px;border-radius:50%;background:#FFC400;display:grid;place-items:center;font-weight:700;font-size:18px;-webkit-print-color-adjust:exact;print-color-adjust:exact}" +
        "h1{font-size:18px;margin:0}header p{margin:0}table{width:100%;border-collapse:collapse}td,th{padding:9px 6px;border-bottom:1px solid #ddd;text-align:left;vertical-align:top}" +
        ".r td:last-child{text-align:right;font-weight:600}.total td{font-size:22px;font-weight:700;border:0;padding-top:16px}.n{text-align:right;white-space:nowrap}small{color:#555}" +
        "button{font:600 15px 'Segoe UI',Arial;background:#FFC400;border:0;border-radius:10px;padding:10px 20px;margin:24px 0;cursor:pointer}@media print{button{display:none}body{margin:0 auto}}";

    private static string Page(string title, string sub, string body) =>
        $"<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>{E(title)}</title><style>{Css}</style></head><body>" +
        $"<header><div class=\"mb\">MB</div><div><h1>MB InfoArte</h1><p>{E(sub)}</p></div></header>{body}<button onclick=\"print()\">Imprimir ou salvar em PDF</button></body></html>";

    public static string ReceiptNumber(int n) => n.ToString("0000", CultureInfo.InvariantCulture);

    public static string Receipt(CentralSession s)
    {
        var start = CentralRules.Local(s.StartedAt);
        long end = s.EndedAt ?? s.StartedAt;
        var rows = new List<(string, string)>
        {
            ("Cliente", s.Customer), ("Computador", s.PcName), ("Data", start.ToString("dd/MM/yyyy", Br)),
            ("Início e fim", $"{start.ToString("HH:mm", Br)} às {CentralRules.Local(end).ToString("HH:mm", Br)}"), ("Tempo", CentralRules.Duration(end - s.StartedAt)),
        };
        if (s.Items.Count > 0) rows.Add(("Serviços", string.Join(", ", s.Items)));
        if (s.Notes.Length > 0) rows.Add(("Observação", s.Notes));
        if (s.Hourly > 0) rows.Add(("Valor por hora", CentralRules.Money(s.Hourly)));
        rows.Add(("Pagamento", CentralRules.ChargeName(s.Charge)));
        string body = "<table class=\"r\">" + string.Concat(rows.Select(r => $"<tr><td>{E(r.Item1)}</td><td>{E(r.Item2)}</td></tr>"))
            + $"<tr class=\"total\"><td>Total</td><td>{E(CentralRules.Money(s.Price))}</td></tr></table><p><small>Este recibo não substitui a nota fiscal.</small></p>";
        return Page("Recibo " + ReceiptNumber(s.Receipt), "Recibo de atendimento nº " + ReceiptNumber(s.Receipt), body);
    }

    public static string MonthTitle(string month) =>
        DateTime.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("MMMM 'de' yyyy", Br) : month;

    /// <summary>Relatório do mês. <paramref name="customer"/>: só os atendimentos de um cliente ou empresa.</summary>
    public static string Month(CentralSessions data, string? customer = null)
    {
        var list = data.Items.Where(s => s.EndedAt is not null && (customer is null || s.Customer == customer)).OrderBy(s => s.StartedAt).ToList();
        var sb = new StringBuilder("<table><tr><th>Data</th><th>Cliente</th><th>Serviços</th><th class=\"n\">Tempo</th><th class=\"n\">Valor</th><th>Pagamento</th></tr>");
        foreach (var s in list)
            sb.Append($"<tr><td>{CentralRules.Local(s.StartedAt).ToString("dd/MM", Br)}</td><td>{E(s.Customer)}<br><small>{E(s.PcName)}</small></td><td>{E(string.Join(", ", s.Items))}</td>")
              .Append($"<td class=\"n\">{CentralRules.Duration(s.EndedAt!.Value - s.StartedAt)}</td><td class=\"n\">{E(CentralRules.Money(s.Price))}</td><td>{CentralRules.ChargeName(s.Charge)}</td></tr>");
        sb.Append("</table><table class=\"r\">");
        void Sum(string name, string value, string css = "") => sb.Append($"<tr{css}><td>{name}</td><td>{E(value)}</td></tr>");
        Sum("Atendimentos", list.Count.ToString(Br));
        Sum("Tempo", CentralRules.Duration(list.Sum(s => s.EndedAt!.Value - s.StartedAt)));
        Sum("Pago", CentralRules.Money(list.Where(s => s.Charge == "pago").Sum(s => s.Price)));
        Sum("A receber", CentralRules.Money(list.Where(s => s.Charge == "a_receber").Sum(s => s.Price)));
        Sum("Total", CentralRules.Money(list.Sum(s => s.Price)), " class=\"total\"");
        sb.Append("</table>");
        string title = "Atendimentos de " + MonthTitle(data.Month);
        return Page(title, customer is null ? title : $"{title} · {customer}", sb.ToString());
    }
}
