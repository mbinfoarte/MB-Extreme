using MBExtreme.Core.Settings;

namespace MBExtreme.Core.Games;

/// <summary>Um modo pronto do Modo Jogo: nome, frase e quais opções da tela Modo Jogo ele liga.</summary>
public sealed record GameModePreset(int Index, string Name, string Text, bool SwitchPlan, bool CleanMemory, bool Smart, bool PauseServices, bool CloseWindows);

/// <summary>
/// Modo Jogo em um clique: Economia, Desempenho e Competitivo. Cada um só marca as opções que já existem na tela Modo Jogo;
/// tudo volta ao que era quando o jogo fecha, como sempre.
/// </summary>
public static class GameModePresets
{
    public static IReadOnlyList<GameModePreset> All { get; } = new[]
    {
        new GameModePreset(0, "Economia", "Sem trocar a energia: dá preferência ao jogo e fecha só ajudantes de fundo. Bom para notebook.",
            SwitchPlan: false, CleanMemory: false, Smart: true, PauseServices: false, CloseWindows: false),
        new GameModePreset(1, "Desempenho", "Energia máxima, prioridade alta, libera RAM e pausa serviços que não fazem falta.",
            SwitchPlan: true, CleanMemory: true, Smart: true, PauseServices: true, CloseWindows: false),
        new GameModePreset(2, "Competitivo", "Tudo do Desempenho e ainda pede para fechar as outras janelas abertas.",
            SwitchPlan: true, CleanMemory: true, Smart: true, PauseServices: true, CloseWindows: true),
    };

    public static void Apply(AppSettings s, GameModePreset p)
    {
        s.BoostSwitchPlan = p.SwitchPlan;
        s.BoostCleanMemory = p.CleanMemory;
        s.BoostSmart = p.Smart;
        s.BoostPauseServices = p.PauseServices;
        s.BoostCloseWindows = p.CloseWindows;
    }

    /// <summary>Qual modo bate com as opções de agora (null = personalizado).</summary>
    public static GameModePreset? Detect(AppSettings s) =>
        All.FirstOrDefault(p => p.SwitchPlan == s.BoostSwitchPlan && p.CleanMemory == s.BoostCleanMemory && p.Smart == s.BoostSmart
                                && p.PauseServices == s.BoostPauseServices && p.CloseWindows == s.BoostCloseWindows);
}

/// <summary>Um jogo na aba Início: tempo jogado e FPS da última medição (null = nunca medido).</summary>
public sealed record GameHomeItem(string Id, string Name, double MinutesPlayed, DateTime? LastPlayed, double? LastAvgFps, double? LastLow1Fps)
{
    public string Line => GameHome.Playtime(MinutesPlayed) + " · " + (LastAvgFps is { } fps ? $"{fps:0} FPS" : "sem medição");
}

/// <summary>Contas da aba Início da Biblioteca de Jogos (só com o que o programa registrou; nada inventado).</summary>
public static class GameHome
{
    /// <summary>"menos de 1 min", "35 min", "4 h", "4 h 20".</summary>
    public static string Playtime(double minutes)
    {
        if (minutes < 1) return "menos de 1 min";
        int total = (int)Math.Round(minutes);
        if (total < 60) return total + " min";
        int h = total / 60, m = total % 60;
        return m == 0 ? h + " h" : $"{h} h {m:00}";
    }

    /// <summary>Jogos já abertos, do mais recente para o mais antigo.</summary>
    public static IReadOnlyList<GameHomeItem> Recent(IEnumerable<InstalledGame> games, Func<string, GameSettings> settings,
        Func<string, IReadOnlyList<PerfSession>> sessions, int max = 4) =>
        games
            .Select(g => (Game: g, S: settings(g.Id)))
            .Where(x => x.S.LastPlayed is not null)
            .OrderByDescending(x => x.S.LastPlayed)
            .Take(max)
            .Select(x =>
            {
                var last = sessions(x.Game.Id).OrderBy(p => p.StartedAt).LastOrDefault(p => p.AvgFps > 0);
                return new GameHomeItem(x.Game.Id, x.Game.Name, x.S.MinutesPlayed, x.S.LastPlayed, last?.AvgFps, last?.Low1Fps);
            })
            .ToList();
}
