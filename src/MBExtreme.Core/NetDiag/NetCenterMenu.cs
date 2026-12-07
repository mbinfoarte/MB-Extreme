using System.Globalization;

namespace MBExtreme.Core.NetDiag;

/// <summary>
/// Menu lateral da Central de Rede: Visão geral primeiro, o resto em ordem alfabética e Relatórios sempre no fim.
/// DNS, Teste de internet e Wi-Fi viraram cartões da Visão geral; Analisador e Rotas viraram "Ping e rotas".
/// </summary>
public static class NetCenterMenu
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly (string Key, string Title)[] Middle =
    {
        ("games", "Ping dos jogos"),
        ("lan", "Rede local e conflitos"),
        ("net-tweaks", "Otimizações de rede"),
        ("pingroute", "Ping e rotas"),
        ("repair", "Reparação"),
    };

    /// <summary>Itens do menu, na ordem em que aparecem.</summary>
    public static IReadOnlyList<(string Key, string Title)> Sections { get; } =
        new[] { ("overview", "Visão geral") }
            .Concat(Middle.OrderBy(x => x.Title, StringComparer.Create(PtBr, ignoreCase: true)))
            .Append(("reports", "Relatórios e histórico"))
            .ToArray();

    /// <summary>Telas que abrem de dentro da Visão geral (sem item no menu): detalhes do DNS, do Wi-Fi e o teste de internet completo.</summary>
    public static IReadOnlySet<string> SubViews { get; } = new HashSet<string>(StringComparer.Ordinal) { "dns", "speedtest", "wifi" };

    /// <summary>Seção que abre para uma chave antiga ou de outra tela (busca, Painel, atalhos).</summary>
    public static string SectionOf(string key) => key switch
    {
        "netanalyzer" or "route" => "pingroute",
        _ when Sections.Any(s => s.Key == key) || SubViews.Contains(key) => key,
        _ => "overview",
    };

    /// <summary>Item do menu que fica aceso: as telas de dentro da Visão geral acendem a Visão geral.</summary>
    public static string MenuKeyOf(string key) => SubViews.Contains(key) ? "overview" : SectionOf(key);
}

/// <summary>Cartão de DNS da Visão geral: o DNS em uso e os dois mais rápidos, medidos sozinhos a cada 3 minutos (só leitura).</summary>
public static class DnsLive
{
    /// <summary>De quanto em quanto tempo o cartão mede de novo (são poucas consultas pequenas: quase nada de internet).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(3);

    public sealed record Entry(string Name, string Ip, double Ms);

    public sealed record Summary(Entry? Current, IReadOnlyList<Entry> Best, bool CurrentIsBest);

    /// <summary>Separa "Cloudflare (1.1.1.1)" em nome e IP.</summary>
    public static (string Name, string Ip) Split(string resolver)
    {
        int open = resolver.LastIndexOf(" (", StringComparison.Ordinal);
        return open > 0 && resolver.EndsWith(')') ? (resolver[..open], resolver[(open + 2)..^1]) : (resolver, "");
    }

    /// <summary>O DNS da placa que respondeu mais rápido e os dois servidores mais rápidos de todos.</summary>
    public static Summary From(DnsSuiteResult result, IReadOnlyList<string> nicDns)
    {
        var ok = result.Resolvers.Where(r => r.Ok && r.Ms is not null)
            .Select(r => { var (n, ip) = Split(r.Resolver); return new Entry(n, ip, r.Ms!.Value); })
            .OrderBy(e => e.Ms).ToList();
        var current = ok.FirstOrDefault(e => nicDns.Contains(e.Ip));
        var best = ok.Take(2).ToList();
        return new Summary(current, best, current is not null && best.Count > 0 && best[0].Ip == current.Ip);
    }

    /// <summary>Frase curta embaixo do cartão.</summary>
    public static string Advice(Summary s) => s switch
    {
        { Best.Count: 0 } => "Nenhum servidor respondeu agora. Confira a internet.",
        { Current: null } => $"O mais rápido agora é o {s.Best[0].Name}.",
        { CurrentIsBest: true } => "Você já usa o DNS mais rápido agora.",
        _ when s.Current!.Ms - s.Best[0].Ms < 10 => "Seu DNS está bom. A diferença para o mais rápido é pequena.",
        _ => $"O {s.Best[0].Name} está {s.Current!.Ms - s.Best[0].Ms:0} ms mais rápido. Dá para trocar e voltar quando quiser.",
    };
}
