using System.Net;
using System.Text;
using System.Text.Json;
using MBExtreme.Core.Licensing;
using MBExtreme.Core.Remote;
using Xunit;

namespace MBExtreme.Core.Tests;

public class CentralTests
{
    private const long Now = 1_800_000_000_000;

    private static CentralPc Pc(string id, string name, bool account = true, bool online = true, long? help = null, bool inSession = false, string owner = "") =>
        new(id, account ? "u" + id : "", account, owner, "", "123456789", name, "", "", "", "free", "", Now, Now, online, help, inSession, false);

    private static CentralCustomer Customer(CustomerSub[]? subs = null, CustomerKey[]? keys = null) =>
        new("u1", "Ana", "ana@exemplo.com", "11999990000", Now, (subs ?? []).ToList(), (keys ?? []).ToList(), new());

    [Fact]
    public void Lista_mostra_pastas_depois_com_conta_e_sem_conta_com_o_pedido_de_ajuda_em_cima()
    {
        var data = new CentralPcs(new()
        {
            Pc("1", "ZETA"), Pc("2", "alfa"), Pc("3", "BETA", help: Now - 1000), Pc("4", "CAIXA", account: false), Pc("5", "GAMA", help: Now - 9000), Pc("6", "LOJA", account: false, online: false),
        }, Now, new() { new("g2", "Zoo", new()), new("g1", "Ágata", new() { "4", "2", "sumiu" }) });

        var all = CentralRules.Sections(data, "todos", "");
        Assert.Equal(new[] { "Ágata", "Zoo", "Com conta", "Sem conta · plano grátis" }, all.Select(s => s.Title));
        Assert.Equal(new[] { "alfa", "CAIXA" }, all[0].Items.Select(p => p.PcName));
        Assert.Empty(all[1].Items);   // pasta vazia continua na tela, para poder apagar
        Assert.Equal(new[] { "GAMA", "BETA", "ZETA" }, all[2].Items.Select(p => p.PcName));   // quem pediu primeiro vem primeiro

        Assert.Equal(new[] { "GAMA", "BETA" }, CentralRules.Sections(data, "ajuda", "").Single().Items.Select(p => p.PcName));
        Assert.DoesNotContain(CentralRules.Sections(data, "online", "").SelectMany(s => s.Items), p => p.PcName == "LOJA");
        Assert.Equal("Ágata", CentralRules.Sections(data, "todos", "ágata").Single().Title);   // buscar pelo nome da pasta traz os PCs dela
        Assert.Equal(6, CentralRules.Sections(data, "todos", "123 456 789").Sum(s => s.Items.Count));
    }

    [Fact]
    public void Ajuda_some_do_destaque_durante_o_atendimento()
    {
        Assert.True(Pc("1", "A", help: Now).Asking);
        Assert.False(Pc("1", "A", help: Now, inSession: true).Asking);
        Assert.False(Pc("1", "A", online: false, help: Now).Asking);
    }

    [Theory]
    [InlineData("Intel(R) Core(TM) i5-12400F CPU @ 2.50GHz", "NVIDIA GeForce RTX 3050", "i5-12400F · RTX 3050")]
    [InlineData("AMD Ryzen 7 5700X 8-Core Processor", "AMD Radeon RX 6600", "Ryzen 7 5700X · Radeon RX 6600")]
    [InlineData("12th Gen Intel(R) Core(TM) i7-1255U", "Intel(R) Iris(R) Xe Graphics", "i7-1255U · Iris Xe")]
    [InlineData("", "", "")]
    public void Pecas_em_poucas_letras(string cpu, string gpu, string expected) => Assert.Equal(expected, CentralRules.Parts(cpu, gpu));

    [Fact]
    public void Tempo_valor_e_dinheiro()
    {
        Assert.Equal("1h 24min", CentralRules.Duration(84 * 60_000));
        Assert.Equal("2h", CentralRules.Duration(120 * 60_000));
        Assert.Equal("0 min", CentralRules.Duration(-5));
        Assert.Equal(168, CentralRules.Price(84 * 60_000, 120));
        Assert.Equal("R$ 1.520,50", CentralRules.Money(1520.5));
        Assert.Equal(1200, CentralRules.ParseMoney("R$ 1.200,00"));
        Assert.Equal(1200, CentralRules.ParseMoney("1.200"));
        Assert.Equal(120.5, CentralRules.ParseMoney("120.50"));
        Assert.Equal(0, CentralRules.ParseMoney(""));
        Assert.Null(CentralRules.ParseMoney("abc"));
        Assert.Null(CentralRules.ParseMoney("-5"));
    }

    [Fact]
    public void Resumo_do_cliente()
    {
        long day = 86_400_000;
        var sub = new CustomerSub("active", "gamer", "year", 200, 50, 200, Now + 3 * day, Now, false);
        var s = CentralRules.Summarize(Customer(new[] { sub }), Now);
        Assert.Equal(("assinante", "Gamer", "Anual", 150.0, 200.0, true, true), (s.Kind, s.Plan, s.Interval, s.Paid, s.PaidThisMonth, s.Expiring, s.Active));

        var key = new CustomerKey("k1", "mb-extreme", "MBXT-****", "tecnico", false, "Ativa", 5, null);
        s = CentralRules.Summarize(Customer(new[] { sub with { Status = "canceled" } }, new[] { key }), Now);
        Assert.Equal(("chave", "Técnico", 5, "k1", false), (s.Kind, s.Plan, s.Seats, s.Target!.Id, s.Expiring));
        Assert.Equal("vencido", CentralRules.Summarize(Customer(keys: new[] { key with { Status = "revoked" } }), Now).Kind);

        var trial = key with { Id = "t1", IsTrial = true, ExpiresAtMs = Now + day };
        Assert.Equal("teste", CentralRules.Summarize(Customer(keys: new[] { trial }), Now).Kind);
        Assert.Equal("Teste usado", CentralRules.Summarize(Customer(keys: new[] { trial with { ExpiresAtMs = Now - 1 } }), Now).Plan);
        Assert.Equal("gratis", CentralRules.Summarize(Customer(), Now).Kind);
    }

    private static CentralSession Session(string group = "", string charge = "a_receber") => new("s1", "1", "RECEPCAO", "Carla <b>", "c@exemplo.com", group, Now, Now + 84 * 60_000,
        new() { "Drivers", "Limpeza" }, "", 120, charge == "nao_cobrar" ? 0 : 168, charge, charge == "nao_cobrar" ? 0 : 9);

    [Fact]
    public void Recibo_tem_numero_valor_e_aviso_e_nao_aceita_codigo_no_nome()
    {
        string html = CentralPrint.Receipt(Session());
        foreach (string part in new[] { "nº 0009", "1h 24min", "R$ 168,00", "Drivers, Limpeza", "Este recibo não substitui a nota fiscal.", "Carla <b>" }) Assert.Contains(part, WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("Carla <b>", html);
        Assert.Contains("Padaria", CentralPrint.Receipt(Session("Padaria")));
        string text = CentralRules.SessionText(Session());
        Assert.Contains("Total: R$ 168,00", text);
        Assert.DoesNotContain("Total", CentralRules.SessionText(Session(charge: "nao_cobrar")));
    }

    [Fact]
    public void Relatorio_do_mes_soma_so_o_cliente_escolhido()
    {
        var data = new CentralSessions("2027-01", new() { Session("Padaria"), Session("Loja", "pago"), Session() with { EndedAt = null } }, new(2, 168, 168, 168), 120, Now);
        string all = CentralPrint.Month(data), one = CentralPrint.Month(data, "Loja");
        Assert.Contains("janeiro de 2027", all);
        Assert.Contains("R$ 336,00", all);
        Assert.DoesNotContain("Padaria", one);
        Assert.DoesNotContain("R$ 336,00", one);
    }

    [Fact]
    public void WhatsApp_so_com_telefone_valido()
    {
        Assert.Equal("https://wa.me/5511999990000?text=oi%20voc%C3%AA", CentralRules.WhatsApp("(11) 99999-0000", "oi você"));
        Assert.Null(CentralRules.WhatsApp("123", "oi"));
        Assert.Null(CentralRules.WhatsApp(null, "oi"));
    }

    private sealed class Fake(HttpStatusCode code, string reply) : HttpMessageHandler
    {
        public string Path = "", Body = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken token)
        {
            Path = r.RequestUri!.AbsolutePath;
            Body = await r.Content!.ReadAsStringAsync(token);
            return new(code) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task Central_manda_a_acao_e_trata_as_recusas()
    {
        var ok = new Fake(HttpStatusCode.OK, """{"id":"s9","startedAt":5}""");
        var started = await new CentralClient(new HttpClient(ok), "https://x.test/", "lic", "pc").CallAsync<SessionStarted>("startSession", new { deviceId = "abc" });
        Assert.Equal(new SessionStarted("s9", 5), started);
        Assert.Equal("/v1/admin/central", ok.Path);
        using var body = JsonDocument.Parse(ok.Body);
        Assert.Equal("startSession", body.RootElement.GetProperty("action").GetString());
        Assert.Equal("abc", body.RootElement.GetProperty("data").GetProperty("deviceId").GetString());

        await Assert.ThrowsAsync<NotAdminException>(() => new CentralClient(new HttpClient(new Fake(HttpStatusCode.Forbidden, "{}")), "https://x.test", "l", "p").DoAsync("computers"));
        var ex = await Assert.ThrowsAsync<LicenseNetworkException>(() => new CentralClient(new HttpClient(new Fake(HttpStatusCode.BadRequest, """{"message":"Já existe um grupo com esse nome."}""")), "https://x.test", "l", "p").DoAsync("saveGroup"));
        Assert.Equal("Já existe um grupo com esse nome.", ex.Message);
    }

    [Fact]
    public async Task Pc_sem_conta_usa_o_endereco_de_visitante_com_o_segredo()
    {
        var beat = new SupportBeat("123456789", "CAIXA", "", "", "", false, false);
        var fake = new Fake(HttpStatusCode.OK, "{}");
        await new InviteClient(new HttpClient(fake), "https://x.test").SupportHeartbeatAsync(null, "pc", "seg", beat);
        Assert.Equal("/v1/support/visitor", fake.Path);
        Assert.Contains("\"secret\":\"seg\"", fake.Body);
        await new InviteClient(new HttpClient(fake), "https://x.test").SupportHeartbeatAsync("lic", "pc", "seg", beat);
        Assert.Equal("/v1/support/heartbeat", fake.Path);
    }

    [Fact]
    public async Task Mensagens_do_administrador()
    {
        var fake = new Fake(HttpStatusCode.OK, """{"items":[{"id":"m1","kind":"promocao","title":"20%","text":"Até dia 31","link":"planos","screen":"","button":"Ver planos","startAt":1}]}""");
        var client = new InviteClient(new HttpClient(fake), "https://x.test");
        Assert.Equal("Ver planos", Assert.Single(await client.MessagesAsync(null, "pc")).Button);
        await client.MessageShownAsync(null, "pc", "m1", true);
        Assert.Contains("\"clicked\":true", fake.Body);
    }

    [Fact]
    public void Suporte_rapido_vem_ligado_e_quem_recusou_continua_desligado()
    {
        Assert.True(new SupportPrefs().QuickOn);
        Assert.True(new SupportPrefs(QuickSupport: true).QuickOn);
        Assert.False(new SupportPrefs(QuickSupport: false).QuickOn);
        Assert.Matches("^[0-9a-f]{64}$", SupportPrefs.NewSecret());
        Assert.NotEqual(SupportPrefs.NewSecret(), SupportPrefs.NewSecret());
    }
}
