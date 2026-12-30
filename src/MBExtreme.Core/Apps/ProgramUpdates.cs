using System.Text.RegularExpressions;
using MBExtreme.Core.Diagnostics;

namespace MBExtreme.Core.Apps;

/// <summary>Tipo de programa na roda da tela Programas > Atualizar.</summary>
public sealed record ProgramCategory(string Id, string Title, string Glyph);

/// <summary>Situação de um tipo na roda: o texto embaixo do nome, a cor e os programas com versão nova.</summary>
public sealed record ProgramCategorySummary(ProgramCategory Category, string Status, WheelState State, IReadOnlyList<WingetApp> Items);

/// <summary>
/// Atualizar programas no estilo da roda: separa os programas com versão nova por tipo (pelo catálogo do MB e, fora dele, pelo nome),
/// monta a situação de cada tipo e a ordem da atualização (um tipo de cada vez, na ordem da roda). Só organiza; quem atualiza é o winget.
/// </summary>
public static class ProgramUpdates
{
    public const string Others = "outros";

    /// <summary>Os tipos, em ordem alfabética, com "Outros" no fim.</summary>
    public static IReadOnlyList<ProgramCategory> Categories { get; } = new[]
    {
        new ProgramCategory("comunicacao", "Comunicação", ""),
        new ProgramCategory("criacao", "Criação", ""),
        new ProgramCategory("documentos", "Documentos", ""),
        new ProgramCategory("jogos", "Jogos", ""),
        new ProgramCategory("navegadores", "Navegadores", ""),
        new ProgramCategory("programacao", "Programação", ""),
        new ProgramCategory("utilitarios", "Utilitários", ""),
        new ProgramCategory("video", "Vídeo e música", ""),
        new ProgramCategory(Others, "Outros", ""),
    };

    public static ProgramCategory Category(string id) => Categories.FirstOrDefault(c => c.Id == id) ?? Categories[^1];

    // categorias do catálogo de instalação do MB → tipo da roda
    private static readonly Dictionary<string, string> CatalogMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Acesso remoto"] = "utilitarios", ["ArtCraft"] = "criacao", ["Bibliotecas do Windows"] = "utilitarios", ["Compactadores"] = "utilitarios",
        ["Comunicação"] = "comunicacao", ["Criação"] = "criacao", ["Diagnóstico"] = "utilitarios", ["Documentos"] = "documentos",
        ["Edição de vídeo"] = "video", ["Impressão 3D"] = "criacao", ["Java"] = "programacao", ["Jogos"] = "jogos", ["Navegadores"] = "navegadores",
        ["Nuvem"] = "utilitarios", ["Programação"] = "programacao", ["Redes sociais"] = "comunicacao", ["Segurança"] = "utilitarios",
        ["Streaming"] = "video", ["Utilitários"] = "utilitarios", ["Vídeo e música"] = "video",
    };

    // fora do catálogo, pelo nome: palavras inteiras (curtas, que dariam engano dentro de outras) e pedaços do nome
    private static readonly (string Id, string[] Words, string[] Parts)[] Rules =
    {
        ("navegadores", new[] { "edge", "opera", "brave" }, new[] { "chrome", "firefox", "vivaldi", "browser", "navegador" }),
        ("comunicacao", new[] { "zoom", "teams", "slack", "signal" }, new[] { "discord", "whatsapp", "telegram", "skype", "thunderbird", "outlook" }),
        ("jogos", new[] { "steam", "epic", "gog", "ea", "riot", "xbox", "battle" }, new[] { "ubisoft", "rockstar", "playnite", "launcher", "games", "heroic" }),
        ("programacao", new[] { "git", "node", "java", "jdk", "go", "rust", "sdk" }, new[] { "github", "vscode", "visualstudio", "python", "docker", "postman", "notepad++", "powershell", "terminal", "cursor", "jetbrains" }),
        ("documentos", new[] { "pdf", "word", "deck", "grid", "office" }, new[] { "excel", "powerpoint", "libreoffice", "onlyoffice", "notion", "obsidian", "clickup", "evernote", "acrobat", "sumatra" }),
        ("video", new[] { "vlc", "obs", "mpc", "film", "sound", "effect", "muse" }, new[] { "spotify", "audacity", "music", "video", "premiere", "davinci", "resolve", "handbrake", "capcut", "potplayer", "musehub" }),
        ("criacao", new[] { "cad", "3d", "photo", "design", "vector", "texture", "material", "light", "paint" }, new[] { "figma", "blender", "gimp", "krita", "inkscape", "photoshop", "affinity", "canva", "bambu", "cura", "prusa", "orca", "sketchup", "fusion" }),
        ("utilitarios", new[] { "zip", "rar" }, new[] { "7zip", "winrar", "cpuid", "cpu-z", "hwinfo", "crystal", "everything", "powertoys", "revo", "anydesk", "teamviewer", "rufus", "afterburner", "runtime", "redistributable", "vcredist", "nvidia", "driver" }),
    };

    private static readonly Regex Word = new(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+[a-z]*", RegexOptions.Compiled);

    /// <summary>Palavras do nome e do id ("CADCraft" → cad, craft; "Git.Git" → git).</summary>
    public static IReadOnlySet<string> Words(string text) =>
        Word.Matches(text).Select(m => m.Value.ToLowerInvariant()).ToHashSet();

    /// <summary>Tipo do programa: o do catálogo do MB, se ele estiver lá; senão pelo nome; senão "Outros".</summary>
    public static string CategoryIdOf(WingetApp app, IEnumerable<CatalogApp>? catalog = null)
    {
        var entry = (catalog ?? WingetService.Catalog).FirstOrDefault(c => string.Equals(c.Id, app.Id, StringComparison.OrdinalIgnoreCase));
        if (entry is not null && CatalogMap.TryGetValue(entry.Category, out var mapped)) return mapped;
        string text = app.Id + " " + app.Name;
        string lower = text.ToLowerInvariant();
        var words = Words(text);
        foreach (var (id, w, parts) in Rules)
            if (w.Any(words.Contains) || parts.Any(p => lower.Contains(p))) return id;
        return Others;
    }

    /// <summary>Situação de cada tipo. <paramref name="searched"/> false: ainda não procurou (todos "Não verificado").</summary>
    public static IReadOnlyList<ProgramCategorySummary> Build(IReadOnlyList<WingetApp> upgrades, bool searched, IEnumerable<CatalogApp>? catalog = null)
    {
        var cat = catalog?.ToList();
        return Categories.Select(c =>
        {
            var items = upgrades.Where(a => CategoryIdOf(a, cat) == c.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var (status, state) = !searched ? ("Não verificado", WheelState.Pending)
                : items.Count == 0 ? ("Em dia", WheelState.Ok)
                : (items.Count == 1 ? "1 atualização" : $"{items.Count} atualizações", WheelState.Attention);
            return new ProgramCategorySummary(c, status, state, items);
        }).ToList();
    }

    /// <summary>Ordem da atualização: um grupo por tipo, na ordem da roda.</summary>
    public static IReadOnlyList<(ProgramCategory Category, IReadOnlyList<WingetApp> Items)> Plan(IEnumerable<WingetApp> chosen, IEnumerable<CatalogApp>? catalog = null)
    {
        var cat = catalog?.ToList();
        var list = chosen.ToList();
        return Categories.Select(c => (c, (IReadOnlyList<WingetApp>)list.Where(a => CategoryIdOf(a, cat) == c.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .Where(g => g.Item2.Count > 0).ToList();
    }

    /// <summary>Texto do tipo da vez: "Atualizando 2 de 5".</summary>
    public static string Progress(int current, int total) => $"Atualizando {current} de {total}";

    /// <summary>Texto do tipo no fim: "Atualizado" ou quantos não atualizaram.</summary>
    public static (string Status, WheelState State) Result(int ok, int failed, bool reboot = false) => failed switch
    {
        0 => (reboot ? "Atualizado (reinicie)" : "Atualizado", WheelState.Ok),
        1 => ("1 não atualizou", WheelState.Bad),
        _ => ($"{failed} não atualizaram", WheelState.Bad),
    };

    /// <summary>Frase depois de procurar.</summary>
    public static string Summary(IReadOnlyList<WingetApp> upgrades) => upgrades.Count switch
    {
        0 => "Todos os programas estão em dia.",
        1 => "1 programa tem versão nova. Confira a lista e clique em Atualizar no centro.",
        _ => $"{upgrades.Count} programas têm versão nova. Confira a lista e clique em Atualizar no centro.",
    };
}
