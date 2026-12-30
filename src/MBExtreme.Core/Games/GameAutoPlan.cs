using System.Security.Cryptography;
using System.Text;
using MBExtreme.Core.Tweaks;

namespace MBExtreme.Core.Games;

/// <summary>
/// Preparo automático de um jogo encontrado: com Perfil MB, usa o perfil; sem ele, usa o plano geral de desempenho máximo.
/// Entra só o que é de risco baixo e não pede para reiniciar. O que vale para o PC todo liga quando o jogo abre e sai quando ele fecha.
/// </summary>
public static class GameAutoPlan
{
    /// <summary>Ajustes do Windows deste jogo, com a energia máxima primeiro (os outros ajustes de energia valem para o plano ativo).</summary>
    public static IReadOnlyList<string> Tweaks(GameProfile profile, IReadOnlyList<Tweak> catalog) =>
        new[] { "perf-power-ultimate", "power-pcie-aspm" }.Concat(profile.TweakIds).Concat(GameNetworkPlan.TweakIds).Distinct()
            .Where(id => catalog.FirstOrDefault(t => t.Id == id) is { Risk: TweakRisk.Low, RequiresRestart: false }).ToList();

    /// <summary>Ajuste de energia: num notebook, só com o carregador ligado.</summary>
    public static bool IsEnergy(string tweakId) => tweakId.StartsWith("power-", StringComparison.Ordinal) || tweakId.StartsWith("perf-power-", StringComparison.Ordinal);

    /// <summary>Versão do preparo: muda quando o Perfil MB do jogo é editado no site, para preparar de novo.</summary>
    public static string Version(GameTitle? title) => title is null
        ? "geral-1"
        : title.Key + "@" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(GameTitles.ToJson(new[] { title }))))[..12];

    /// <summary>Falta preparar? Não repete o que está pronto, não mexe no que a pessoa desfez e precisa saber o executável.</summary>
    public static bool Needs(InstalledGame game, GameSettings s, GameTitle? title) =>
        game.ExeName is not null && !s.NoAuto && (!s.AutoProfile || s.OptimizedAt is null || s.ProfileOffered != Version(title));

    /// <summary>O jogo está pronto: ganha o raio amarelo na capa.</summary>
    public static bool Ready(GameSettings s) => s.AutoProfile && s.OptimizedAt is not null;

    /// <summary>Nomes genéricos demais para vigiar: outro programa com o mesmo nome ligaria o Modo Jogo à toa.</summary>
    public static bool CanWatch(string processName) =>
        processName.Length >= 2 && processName.ToLowerInvariant() is not ("launcher" or "setup" or "start" or "java" or "javaw" or "client" or "app" or "main" or "nw" or "electron" or "explorer");
}
