using System.Globalization;

namespace MBExtreme.Core.Network;

/// <summary>Um jogo do "Ping por jogo": os servidores vêm da lista oficial (Valve) ou da região da nuvem onde o jogo fica (aproximado).</summary>
/// <param name="Exact">true quando mede os servidores do próprio jogo (relays da Valve); false quando mede a região da nuvem na mesma cidade.</param>
/// <param name="Regions">Chaves do <see cref="GameServers.Static"/> nas cidades onde o jogo tem servidores (vazio nos jogos da Valve).</param>
public sealed record PingGame(string Id, string Name, bool Exact, IReadOnlyList<string> Regions);

/// <summary>Nota do servidor no "Ping por jogo".</summary>
public enum GameGrade { Otimo, Bom, Regular, Ruim }

/// <summary>
/// "Ping por jogo": a pessoa escolhe o jogo e o MB mede todos os servidores dele ao mesmo tempo (ping, variação e perda), com nota e o
/// melhor em destaque. Só mede: não desvia a conexão nem muda nada na rede.
/// </summary>
public static class GamePing
{
    /// <summary>Quantas medidas por servidor numa medição.</summary>
    public const int Tries = 20;

    /// <summary>Quantos relays da Valve, os mais perto de você, entram na lista de CS2 e Dota 2.</summary>
    public const int ValveNearest = 8;

    /// <summary>Aviso dos jogos que não publicam os endereços dos servidores.</summary>
    public const string ApproxNote = "Região do servidor (aproximado): o MB mede a nuvem na mesma cidade dos servidores do jogo. O ping real fica perto disso, mas pode variar alguns ms.";

    public const string ExactNote = "Servidores oficiais da Valve, lidos da própria Steam.";

    private static PingGame Approx(string id, string name, params string[] regions) => new(id, name, false, regions);

    /// <summary>Os jogos, em ordem alfabética.</summary>
    public static IReadOnlyList<PingGame> Games { get; } = new[]
    {
        Approx("battlefield", "Battlefield", "aws-sa-east-1", "aws-us-east-1", "aws-us-east-2", "aws-eu-central-1"),
        new PingGame("cs2", "CS2", true, Array.Empty<string>()),
        new PingGame("dota2", "Dota 2", true, Array.Empty<string>()),
        Approx("eafc", "EA Sports FC", "aws-sa-east-1", "aws-us-east-1", "aws-eu-west-1"),
        Approx("efootball", "eFootball", "aws-sa-east-1", "aws-us-east-1", "aws-ap-northeast-1"),
        Approx("fortnite", "Fortnite", "aws-sa-east-1", "aws-us-east-1", "aws-us-east-2", "aws-us-west-2", "aws-eu-central-1", "aws-eu-west-2"),
        Approx("freefire", "Free Fire (PC)", "aws-sa-east-1", "aws-us-east-1"),
        Approx("lol", "League of Legends", "aws-sa-east-1", "oci-sa-santiago-1", "aws-us-east-1", "aws-us-east-2"),
        Approx("valorant", "Valorant", "aws-sa-east-1", "oci-sa-santiago-1", "aws-mx-central-1", "aws-us-east-1"),
        Approx("warzone", "Warzone", "aws-sa-east-1", "aws-us-east-1", "aws-us-east-2", "aws-eu-central-1"),
    }.OrderBy(g => g.Name, StringComparer.Create(new CultureInfo("pt-BR"), CompareOptions.IgnoreCase)).ToList();

    public static PingGame? Find(string id) => Games.FirstOrDefault(g => g.Id == id);

    /// <summary>
    /// Servidores a medir para o jogo. Valve: os relays mais perto de você (ou os do Brasil primeiro, se a posição for desconhecida).
    /// Outros: as regiões do jogo que estão no catálogo, na ordem da lista do jogo.
    /// </summary>
    public static IReadOnlyList<PingTarget> TargetsFor(PingGame game, IEnumerable<PingTarget> catalog, double lat, double lon, int valveCount = ValveNearest)
    {
        var list = catalog.ToList();
        if (game.Exact)
        {
            var valve = list.Where(t => t.Provider == "Valve" && !double.IsNaN(t.Lat)).GroupBy(t => t.Key).Select(g => g.First()).ToList();
            var ordered = double.IsNaN(lat) || double.IsNaN(lon)
                ? valve.OrderBy(t => t.Group == GameServers.Brazil ? 0 : t.Group == GameServers.SouthAmerica ? 1 : 2).ThenBy(t => t.Name, StringComparer.Ordinal)
                : valve.OrderBy(t => GameServers.DistanceKm(lat, lon, t.Lat, t.Lon));
            return ordered.Take(Math.Max(0, valveCount)).ToList();
        }
        var byKey = list.GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.First());
        return game.Regions.Where(byKey.ContainsKey).Select(k => byKey[k]).ToList();
    }

    public static double LossPercent(PingResult r) => r.Sent == 0 ? 0 : 100.0 * r.Lost / r.Sent;

    /// <summary>Nota pelo ping, pela variação e pela perda. Sem resposta ou perda de 10% ou mais é Ruim.</summary>
    public static GameGrade Grade(PingResult r)
    {
        if (r.Median is not double ms) return GameGrade.Ruim;
        double jitter = r.Jitter ?? 0, loss = LossPercent(r);
        if (loss >= 10 || ms > 100 || jitter > 30) return GameGrade.Ruim;
        if (ms <= 30 && jitter <= 5 && loss == 0) return GameGrade.Otimo;
        if (ms <= 60 && jitter <= 10 && loss < 5) return GameGrade.Bom;
        return GameGrade.Regular;
    }

    public static string GradeText(GameGrade g) => g switch
    {
        GameGrade.Otimo => "Ótimo",
        GameGrade.Bom => "Bom",
        GameGrade.Regular => "Regular",
        _ => "Ruim",
    };

    /// <summary>Peso para escolher o melhor: ping + 2× variação + 5 ms por ponto de perda. Sem resposta não concorre.</summary>
    public static double Score(PingResult r) => r.Median is double ms ? ms + 2 * (r.Jitter ?? 0) + 5 * LossPercent(r) : double.PositiveInfinity;

    /// <summary>O melhor servidor medido (null se nenhum respondeu).</summary>
    public static PingResult? Best(IEnumerable<PingResult> results) =>
        results.Where(r => r.Median is not null).OrderBy(Score).ThenBy(r => r.Target.Name, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Lista da tela: o melhor primeiro, depois os outros pelo peso; os sem resposta no fim.</summary>
    public static IReadOnlyList<PingResult> Ranked(IEnumerable<PingResult> results) =>
        results.OrderBy(r => r.Median is null ? 1 : 0).ThenBy(Score).ThenBy(r => r.Target.Name, StringComparer.Ordinal).ToList();

    /// <summary>Frase do resultado para quem não é técnico.</summary>
    public static string Summary(PingGame game, IReadOnlyList<PingResult> results)
    {
        if (results.Count == 0) return "Nenhum servidor desse jogo foi encontrado agora. Tente de novo em alguns minutos.";
        if (Best(results) is not { } best) return $"Nenhum servidor de {game.Name} respondeu. Confira se a internet está funcionando.";
        string where = game.Exact ? best.Target.Name : best.Target.Name + " (aproximado)";
        string grade = GradeText(Grade(best)).ToLowerInvariant();
        return $"Melhor servidor para {game.Name}: {where}, {best.Median:0} ms ({grade}). Escolha essa região no jogo, se ele deixar.";
    }
}
