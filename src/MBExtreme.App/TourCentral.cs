using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace MBExtreme.UI;

/// <summary>Respostas de exemplo da Central do administrador, só para as fotos das telas no GitHub Actions. Nomes e valores inventados.</summary>
internal sealed class TourCentral : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        object reply = Reply(body.RootElement.TryGetProperty("action", out var a) ? a.GetString() : "");
        return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(reply), Encoding.UTF8, "application/json") };
    }

    private static object Reply(string? action)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), min = 60_000, day = 86_400_000;
        object Pc(string id, string pc, string name, string plan, bool online, bool account = true, long? help = null, bool busy = false, long seen = 0) => new
        {
            deviceId = id, uid = account ? "u" + id : "", account, name, email = account ? $"cliente{id}@exemplo.com" : "", rustdeskId = "12345678" + id, pcName = pc, os = "Windows 11 Pro", cpu = "Intel(R) Core(TM) i5-12400 CPU @ 2.50GHz",
            gpu = "NVIDIA GeForce RTX 3060", plan, planStatus = plan == "free" ? "" : "active", lastSeen = now - seen, onlineSince = now - 60 * min, online, helpAt = help, inSession = busy, sessionToday = busy,
        };
        object Session(string id, string pc, string group, long ago, long length, string charge, int receipt) => new
        {
            id, deviceId = "1", pcName = pc, name = "Carla", email = "", group, startedAt = now - ago, endedAt = length == 0 ? (long?)null : now - ago + length, items = new[] { "Drivers", "Limpeza" }, notes = "", hourly = 120,
            price = length == 0 ? 0 : Math.Round(length / 60_000.0 * 2, 2), charge, receipt,
        };
        object Notice(string id, string kind, string title, string text, long ago) => new { id, kind, title, text, uid = "u1", deviceId = "1", atMs = now - ago };
        object Customer(string id, string name, string plan, string interval, long end, double paid) => new
        {
            uid = "u" + id, name, email = $"cliente{id}@exemplo.com", phone = "11999990000", createdAtMs = now - 40 * day, licenses = Array.Empty<object>(),
            subscriptions = plan.Length == 0 ? Array.Empty<object>() : new object[] { new { status = "active", plan, interval, totalPaidBrl = paid, refundedBrl = 0, lastPaidBrl = paid, currentPeriodEndMs = now + end * day, lastPaidAtMs = now, cancelAtPeriodEnd = false } },
            devices = new[] { new { id = "d" + id, name = "PC-" + id, active = true, cpu = "", gpu = "", appVersion = "", lastSeenMs = now } },
        };
        return action switch
        {
            "computers" => new
            {
                now, groups = new[] { new { id = "g1", name = "Padaria Modelo", devices = new[] { "1", "2" } } },
                items = new[]
                {
                    Pc("1", "RECEPCAO", "Carla Exemplo", "tecnico", true, busy: true), Pc("2", "CAIXA-01", "", "free", true, account: false), Pc("3", "PC-GAMER", "Bruno Exemplo", "gamer", true, help: now - 3 * min),
                    Pc("4", "NOTEBOOK-ANA", "Ana Exemplo", "essencial", true), Pc("5", "DESKTOP-7Q2", "", "free", false, account: false, seen: 2 * day), Pc("6", "ESTUDIO", "Davi Exemplo", "creator", false, seen: 5 * 60 * min),
                },
            },
            "sessions" => new
            {
                month = DateTime.Now.ToString("yyyy-MM"), now, hourly = 120, totals = new { count = 2, minutes = 114, paid = 60, due = 168 },
                items = new[] { Session("s3", "PC-GAMER", "", 10 * min, 0, "", 0), Session("s2", "RECEPCAO", "Padaria Modelo", 200 * min, 84 * min, "a_receber", 9), Session("s1", "CAIXA-01", "Padaria Modelo", 400 * min, 30 * min, "pago", 8) },
            },
            "notices" => new
            {
                now, seenAt = now - 60 * min, items = new[]
                {
                    Notice("n1", "ajuda", "Bruno Exemplo pediu ajuda", "PC-GAMER", 3 * min), Notice("n2", "assinatura", "Ana Exemplo assinou o Essencial", "Plano anual", 30 * min),
                    Notice("n3", "computador", "Computador novo sem conta", "CAIXA-01", 90 * min), Notice("n4", "receber", "Padaria Modelo: R$ 168,00 a receber", "Recibo 0009", 2 * day),
                },
            },
            "pulse" => new { items = Array.Empty<object>(), unread = 3, now },
            "customers" => new { generatedAtMs = now, customers = new[] { Customer("3", "Bruno Exemplo", "gamer", "month", 5, 29.9), Customer("4", "Ana Exemplo", "essencial", "year", 360, 149), Customer("1", "Carla Exemplo", "tecnico", "year", 200, 499), Customer("7", "Elisa Exemplo", "", "", 0, 0) } },
            "keys" => new { items = new[] { new { id = "k1", key = "MBXT-****-****-7Q2A", plan = "gamer", trial = false, email = "", note = "", status = "active", seats = 1, days = 365, endMs = (long?)null, used = false, atMs = now }, new { id = "k2", key = "MBXT-****-****-9K1C", plan = "tecnico", trial = false, email = "cliente1@exemplo.com", note = "", status = "active", seats = 5, days = 365, endMs = (long?)(now + 200 * day), used = true, atMs = now - 40 * day } } },
            "reach" => new { pcs = 8, email = 5, whatsapp = new[] { new { name = "Ana Exemplo", hello = "Ana", phone = "11999990000" } } },
            "messages" => new { items = new[] { new { id = "m1", channel = "pc", title = "Ano novo", audience = "todos", atMs = now - 2 * day, received = 42, clicked = 11, total = 0, state = "no ar" } } },
            "feedback" => new { count = 2, average = 4.5, distribution = new[] { 0, 0, 0, 1, 1 }, items = new[] { new { id = "f1", publish = true, onSite = true, stars = 5, likes = new[] { "Limpeza" }, issues = Array.Empty<string>(), comment = "Meu PC ficou bem mais rápido.", version = "", plan = "gamer", atMs = now, email = "cliente3@exemplo.com" } } },
            "payouts" => new { items = new[] { new { id = "p1", name = "Bruno Exemplo", email = "", amount = 45.5, pixKey = "cliente3@exemplo.com", status = "Processando", atMs = now } } },
            _ => new { ok = true },
        };
    }
}
