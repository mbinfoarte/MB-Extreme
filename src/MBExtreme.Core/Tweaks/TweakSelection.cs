using MBExtreme.Core.Apps;

namespace MBExtreme.Core.Tweaks;

/// <summary>Grupos de seleção das páginas de ajustes.</summary>
public enum TweakGroup { Recommended, Safe, Moderate, Advanced, All }

/// <summary>Filtros por objetivo e busca da tela Otimizações.</summary>
public static class TweakFilter
{
    public static readonly IReadOnlyList<(TweakGoal Goal, string Title)> Goals = new[]
    {
        (TweakGoal.None, "Todos os assuntos"),
        (TweakGoal.FpsLatency, "FPS e latência"),
        (TweakGoal.Network, "Rede e ping"),
        (TweakGoal.QualityOfLife, "Qualidade de vida"),
        (TweakGoal.Privacy, "Privacidade e segurança"),
    };

    /// <summary>O ajuste passa no objetivo (None = todos) e contém todas as palavras da busca (sem diferenciar acentos e maiúsculas).</summary>
    public static bool Matches(Tweak t, TweakGoal goal, string? search)
    {
        if (goal != TweakGoal.None && (t.Goals & goal) == 0) return false;
        if (string.IsNullOrWhiteSpace(search)) return true;
        string haystack = Fold($"{t.Title} {t.Description} {t.Effect} {t.Details} {t.Badge}");
        return search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => haystack.Contains(Fold(w), StringComparison.Ordinal));
    }

    /// <summary>"x de y ativas".</summary>
    public static string Counter(int active, int total) => $"{active} de {total} ativa{(total == 1 ? "" : "s")}";

    private static string Fold(string text)
    {
        var normalized = text.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(normalized.Length);
        foreach (char c in normalized)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }
}

/// <summary>Perfis do assistente de pós-formatação.</summary>
public enum PostInstallProfile { Light, Balanced, Extreme }

public static class TweakSelection
{
    /// <summary>Texto da barra de aplicar: "1 mudança", "3 mudanças".</summary>
    public static string PendingText(int count) => count == 1 ? "1 mudança" : $"{count} mudanças";

    /// <summary>Botão de aplicar, que fica sempre em cima: "Aplicar", "Aplicar 1 ajuste", "Aplicar 5 ajustes".</summary>
    public static string ApplyText(int count) => count switch { 0 => "Aplicar", 1 => "Aplicar 1 ajuste", _ => $"Aplicar {count} ajustes" };

    /// <summary>Colunas da lista de ajustes para a largura disponível: três na janela comum e quatro na tela cheia.</summary>
    public static int Columns(double width) => width switch { < 520 => 1, < 780 => 2, < 1200 => 3, _ => 4 };

    /// <summary>O que cada cartão de nível diz embaixo do nome. Sem nível = "Todos".</summary>
    public static string LevelCardText(TweakLevel? level) => level switch
    {
        TweakLevel.Basic => "Só o que é seguro",
        TweakLevel.Advanced => "Seguros e moderados",
        TweakLevel.Extreme => "Inclui risco alto",
        _ => "Ver a lista completa",
    };

    public static string LevelTitle(TweakLevel level) => level switch
    {
        TweakLevel.Basic => "Básico",
        TweakLevel.Advanced => "Avançado",
        _ => "Extreme",
    };

    /// <summary>Uma linha curta do que cada nível marca.</summary>
    public static string LevelHint(TweakLevel level) => level switch
    {
        TweakLevel.Basic => "Básico marca só o que é seguro",
        TweakLevel.Advanced => "Avançado marca risco baixo e médio",
        _ => "Extreme marca também risco alto",
    };

    public static string Title(TweakGroup g) => g switch
    {
        TweakGroup.Recommended => "Recomendados",
        TweakGroup.Safe => "Seguros",
        TweakGroup.Moderate => "Moderados",
        TweakGroup.Advanced => "Avançados",
        _ => "Todos",
    };

    /// <summary>Recomendados = a seleção pronta, sem as preferências; Seguros = risco baixo; Moderados = risco médio; Avançados = risco alto; Todos = tudo.</summary>
    public static bool InGroup(Tweak t, TweakGroup g) => g switch
    {
        TweakGroup.Recommended => t.Recommended && !TweakTypes.IsPreference(t),
        TweakGroup.Safe => t.Risk == TweakRisk.Low,
        TweakGroup.Moderate => t.Risk == TweakRisk.Medium,
        TweakGroup.Advanced => t.Risk == TweakRisk.High,
        _ => true,
    };

    public static IReadOnlyList<Tweak> Select(IEnumerable<Tweak> tweaks, TweakGroup g) => tweaks.Where(t => InGroup(t, g)).ToList();
}

/// <summary>O que cada perfil do pós-formatação marca de saída (você ainda pode marcar e desmarcar cada item).</summary>
public static class PostInstallPlan
{
    public static string Title(PostInstallProfile p) => p switch
    {
        PostInstallProfile.Light => "Leve",
        PostInstallProfile.Balanced => "Equilibrado",
        _ => "Extremo",
    };

    public static string Description(PostInstallProfile p) => p switch
    {
        PostInstallProfile.Light => "Só o recomendado e de risco baixo. Tira propaganda e telemetria sem mexer em nada que você possa sentir falta.",
        PostInstallProfile.Balanced => "Tudo de risco baixo e os aplicativos que quase ninguém usa. Bom para a maioria dos PCs.",
        _ => "Inclui ajustes de risco médio e apps que algumas pessoas usam (ex.: Vincular ao Celular). Leia os avisos: alguns recursos do Windows deixam de funcionar. Risco alto nunca é marcado sozinho.",
    };

    /// <summary>Ajustes marcados pelo perfil. Risco alto nunca entra automaticamente.</summary>
    public static IReadOnlyList<Tweak> Tweaks(PostInstallProfile p, IEnumerable<Tweak> available) => available.Where(t => p switch
    {
        PostInstallProfile.Light => t.Recommended && t.Risk == TweakRisk.Low,
        PostInstallProfile.Balanced => t.Risk == TweakRisk.Low,
        _ => t.Risk is TweakRisk.Low or TweakRisk.Medium,
    }).ToList();

    /// <summary>Aplicativos marcados para remover. "Perigosos" nunca entram automaticamente.</summary>
    public static IReadOnlyList<BloatApp> Apps(PostInstallProfile p, IEnumerable<BloatApp> installed) => installed.Where(a => p switch
    {
        PostInstallProfile.Light => false,
        PostInstallProfile.Balanced => a.Level == AppRemovalLevel.Safe,
        _ => a.Level is AppRemovalLevel.Safe or AppRemovalLevel.Caution,
    }).ToList();
}
