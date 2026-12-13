using System.Globalization;
using MBExtreme.Core.Network;
using Xunit;

namespace MBExtreme.Core.Tests;

public class PingPorJogoTests
{
    private static PingResult R(string name, double? ms, double? jitter = 0, int lost = 0, int sent = 20) =>
        new(new PingTarget(name, name, GameServers.Brazil, "h", 0, 0), ms, jitter, lost, sent);

    [Fact]
    public void Jogos_em_ordem_alfabetica_com_os_pedidos()
    {
        var names = GamePing.Games.Select(g => g.Name).ToList();
        var sorted = names.OrderBy(n => n, StringComparer.Create(new CultureInfo("pt-BR"), CompareOptions.IgnoreCase)).ToList();
        Assert.Equal(sorted, names);
        foreach (var n in new[] { "Battlefield", "CS2", "Dota 2", "EA Sports FC", "eFootball", "Fortnite", "Free Fire (PC)", "League of Legends", "Valorant", "Warzone" })
            Assert.Contains(n, names);
        Assert.Equal(names.Count, GamePing.Games.Select(g => g.Id).Distinct().Count());
    }

    [Fact]
    public void So_Valve_e_exata_e_as_regioes_existem_no_catalogo()
    {
        Assert.Equal(new[] { "cs2", "dota2" }, GamePing.Games.Where(g => g.Exact).Select(g => g.Id).OrderBy(x => x));
        var keys = GameServers.Static.Select(t => t.Key).ToHashSet();
        foreach (var g in GamePing.Games.Where(g => !g.Exact))
        {
            Assert.NotEmpty(g.Regions);
            Assert.All(g.Regions, k => Assert.Contains(k, keys));
            Assert.Contains("aws-sa-east-1", g.Regions);   // todo jogo da lista tem servidor no Brasil
            Assert.Equal(g.Regions.Count, GamePing.TargetsFor(g, GameServers.Static, -23.5, -46.6).Count);
        }
    }

    [Fact]
    public void Valve_pega_os_relays_mais_perto()
    {
        var catalog = new List<PingTarget>(GameServers.Static)
        {
            new("valve-gru", "São Paulo", GameServers.Brazil, "1.1.1.1", -23.5, -46.6, "", "Valve", true),
            new("valve-scl", "Santiago", GameServers.SouthAmerica, "1.1.1.2", -33.4, -70.6, "", "Valve", true),
            new("valve-fra", "Frankfurt", GameServers.Europe, "1.1.1.3", 50.1, 8.7, "", "Valve", true),
        };
        var cs2 = GamePing.Find("cs2")!;
        var near = GamePing.TargetsFor(cs2, catalog, -22.9, -43.2, valveCount: 2);
        Assert.Equal(new[] { "valve-gru", "valve-scl" }, near.Select(t => t.Key));
        Assert.All(GamePing.TargetsFor(cs2, catalog, double.NaN, double.NaN), t => Assert.Equal("Valve", t.Provider));
        Assert.Equal("valve-gru", GamePing.TargetsFor(cs2, catalog, double.NaN, double.NaN)[0].Key);
        Assert.Empty(GamePing.TargetsFor(cs2, GameServers.Static, -23.5, -46.6));   // sem a lista da Steam, nada é inventado
    }

    [Fact]
    public void Notas()
    {
        Assert.Equal(GameGrade.Otimo, GamePing.Grade(R("a", 20, 3)));
        Assert.Equal(GameGrade.Bom, GamePing.Grade(R("a", 45, 8, lost: 0)));
        Assert.Equal(GameGrade.Regular, GamePing.Grade(R("a", 80, 5)));
        Assert.Equal(GameGrade.Regular, GamePing.Grade(R("a", 20, 15)));
        Assert.Equal(GameGrade.Ruim, GamePing.Grade(R("a", 150, 2)));
        Assert.Equal(GameGrade.Ruim, GamePing.Grade(R("a", 20, 2, lost: 2)));   // 10% de perda
        Assert.Equal(GameGrade.Ruim, GamePing.Grade(R("a", null, null, lost: 20)));
        Assert.Equal("Ótimo", GamePing.GradeText(GameGrade.Otimo));
    }

    [Fact]
    public void Melhor_considera_variacao_e_perda()
    {
        var steady = R("Estável", 25, 1);
        var jumpy = R("Instável", 18, 12);
        var lossy = R("Perde", 15, 0, lost: 3);
        var dead = R("Mudo", null, null, lost: 20);
        var all = new[] { jumpy, dead, lossy, steady };
        Assert.Same(steady, GamePing.Best(all));
        Assert.Equal(new[] { "Estável", "Instável", "Perde", "Mudo" }, GamePing.Ranked(all).Select(r => r.Target.Name));
        Assert.Null(GamePing.Best(new[] { dead }));
    }

    [Fact]
    public void Frase_avisa_aproximado_e_nao_inventa()
    {
        var fortnite = GamePing.Find("fortnite")!;
        var cs2 = GamePing.Find("cs2")!;
        Assert.Contains("(aproximado)", GamePing.Summary(fortnite, new[] { R("São Paulo", 12, 1) }));
        Assert.DoesNotContain("aproximado", GamePing.Summary(cs2, new[] { R("São Paulo", 12, 1) }));
        Assert.Contains("Nenhum servidor de CS2 respondeu", GamePing.Summary(cs2, new[] { R("x", null, null, lost: 20) }));
        Assert.Contains("Nenhum servidor desse jogo", GamePing.Summary(cs2, Array.Empty<PingResult>()));
    }
}
