using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace MBExtreme.Core.Games;

/// <summary>É jogo com certeza, ficou em dúvida (o programa pergunta uma vez) ou não é jogo.</summary>
public enum GameVerdict { Nao, Duvida, Jogo }

/// <summary>Um programa instalado, como aparece em Aplicativos instalados do Windows.</summary>
public sealed record InstalledProgram(string Key, string Name, string Publisher, string InstallPath, string? IconPath);

/// <summary>Um item da procura: o jogo e se temos certeza de que é jogo.</summary>
public sealed record GameCandidate(InstalledGame Game, bool Sure);

/// <summary>O que o arquivo MicrosoftGame.config (Xbox / Game Pass) diz do jogo.</summary>
public sealed record XboxGameInfo(string IdentityName, string Publisher, string? DisplayName, string? ExeName, string AppId);

/// <summary>O que o installerdata.xml (EA) diz do jogo: nome e programa que abre.</summary>
public sealed record EaGameInfo(string? Title, string? LauncherFile);

/// <summary>
/// Regras para reconhecer um jogo em qualquer lugar do PC, sem depender de loja: nome conhecido, editora de jogos, arquivos que só
/// jogos têm (motor gráfico, antitrapaça, Steam/Epic/Xbox). Só texto e listas aqui, para poder testar; quem lê o PC é o <see cref="GameScanner"/>.
/// </summary>
public static class GameDiscovery
{
    // palavras que mostram que o item é loja, ferramenta ou componente, mesmo sendo de editora de jogos
    private static readonly HashSet<string> NonGameWords = new(StringComparer.Ordinal)
    {
        "launcher", "updater", "update", "driver", "drivers", "redistributable", "redistributables", "runtime", "sdk", "server", "editor", "studio",
        "tool", "tools", "toolkit", "overlay", "anticheat", "vanguard", "benchmark", "soundtrack", "browser", "client", "plugin",
        "installer", "service", "services", "prerequisites", "hub", "engine", "assistant", "codec", "viewer", "wallpaper",
    };

    private static readonly string[] NonGameNames =
    {
        "ea app", "ea desktop", "origin", "ubisoft connect", "uplay", "battle net", "epic games launcher", "epic online services", "steam", "steamvr",
        "gog galaxy", "riot client", "riot vanguard", "rockstar games launcher", "rockstar games social club", "xbox", "game bar", "playnite",
        "microsoft store", "discord", "faceit", "faceit ac", "gamers club", "mb extreme", "geforce experience", "nvidia app", "3dmark", "obs studio",
        "easy anti cheat", "easyanticheat", "battleye",
    };

    private static readonly string[] GamePublishers =
    {
        "electronic arts", "ubisoft", "rockstar games", "blizzard entertainment", "activision", "riot games", "wargaming", "gaijin", "garena",
        "smilegate", "zepetto", "cognosphere", "hoyoverse", "mihoyo", "krafton", "nexon", "ncsoft", "bethesda", "sega", "capcom", "square enix",
        "bandai namco", "konami", "2k games", "take two", "mojang", "roblox", "innersloth", "level infinite", "pearl abyss", "kuro games",
        "strikerz", "cd projekt", "warner bros games", "wb games", "focus entertainment", "devolver digital", "paradox interactive",
        "playstation", "sony interactive", "embark studios", "grinding gear games", "supercell", "gameloft", "netease games", "respawn",
        "digital extremes", "bohemia interactive", "facepunch", "studio wildcard", "scs software", "codemasters", "fromsoftware", "505 games",
    };

    // jogos da Microsoft Store e os que vêm com o Windows (começo do nome do pacote)
    private static readonly string[] StoreGames =
    {
        "Microsoft.MicrosoftSolitaireCollection", "Microsoft.MicrosoftMahjong", "Microsoft.MicrosoftMinesweeper", "Microsoft.MicrosoftSudoku",
        "Microsoft.MicrosoftJigsaw", "Microsoft.MicrosoftUltimateWordGames", "Microsoft.MicrosoftTreasureHunt", "Microsoft.MicrosoftBingo",
        "Microsoft.MinecraftUWP", "Microsoft.4297127D64EC6", "Microsoft.MinecraftEducationEdition", "king.com.", "ROBLOXCORPORATION.", "GAMELOFTSA.", "A278AB0D.",
    };

    // programas feitos com motor de jogo ou que usam bibliotecas da Steam, mas não são jogo
    private static readonly string[] NotGameFolders =
    {
        "wallpaper_engine", "unity", "unity hub", "unreal engine", "blender", "obs-studio", "steam", "epic games launcher", "ea desktop", "battle.net",
        "riot client", "ubisoft game launcher", "gog galaxy", "rockstar games launcher",
    };

    /// <summary>"EA SPORTS FC™ 27" vira "ea sports fc 27".</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '™' or '®' or '©') continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Nome para mostrar: sem ™ ® © e sem espaço sobrando.</summary>
    public static string CleanName(string s)
    {
        string name = Regex.Replace(s.Replace("™", "").Replace("®", "").Replace("©", ""), @"\s+", " ").Trim();
        return name.StartsWith("Roblox Player", StringComparison.OrdinalIgnoreCase) ? "Roblox" : name;
    }

    /// <summary>Loja, componente ou ferramenta (EA app, Ubisoft Connect, Vanguard, redistribuíveis...).</summary>
    public static bool IsNotGameName(string name)
    {
        string n = Normalize(name);
        if (n.Length == 0) return true;
        if (n is "minecraft launcher" or "minecraft") return false;   // o Minecraft se instala com o nome do iniciador
        if (NonGameNames.Contains(n)) return true;
        return n.Split(' ').Any(NonGameWords.Contains) || n.Contains("anti cheat", StringComparison.Ordinal);
    }

    public static bool IsGamePublisher(string? publisher)
    {
        string p = " " + Normalize(publisher ?? "") + " ";
        return p.Length > 2 && GamePublishers.Any(x => p.Contains(" " + x + " ", StringComparison.Ordinal));
    }

    public static bool IsStoreGame(string packageName) => StoreGames.Any(p => packageName.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>Os arquivos da pasta mostram que é jogo? Recebe caminhos relativos (até 3 níveis).</summary>
    public static bool HasGameFiles(IEnumerable<string> relativePaths)
    {
        foreach (string raw in relativePaths)
        {
            string p = "\\" + raw.Replace('/', '\\').ToLowerInvariant();
            string file = p[(p.LastIndexOf('\\') + 1)..];
            if (file is "unityplayer.dll" or "microsoftgame.config" or "steam_api.dll" or "steam_api64.dll" or "steam_appid.txt" or "gameinfo.gi" or "gameinfo.txt"
                or "globalgamemanagers" or "easyanticheat" or "easyanticheat_eos" or "battleye" or "data.win") return true;
            if (file.EndsWith("-win64-shipping.exe", StringComparison.Ordinal) || file.EndsWith("-wingdk-shipping.exe", StringComparison.Ordinal)) return true;
            if (file.StartsWith("eossdk-win", StringComparison.Ordinal) || file.StartsWith("goggame-", StringComparison.Ordinal)) return true;
            if (p.Contains("\\__installer\\installerdata.xml", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>Junta as pistas: nome, editora, arquivos da pasta e se o próprio Windows marcou o programa como jogo.</summary>
    public static GameVerdict Classify(string name, string? publisher, string? exeName, bool gameFiles, bool windowsSaysGame = false)
    {
        if (IsNotGameName(name)) return GameVerdict.Nao;
        if (GameTitles.Find(name, exeName) is not null) return GameVerdict.Jogo;
        if (gameFiles) return GameVerdict.Jogo;
        if (IsGamePublisher(publisher)) return GameVerdict.Jogo;
        return windowsSaysGame ? GameVerdict.Duvida : GameVerdict.Nao;
    }

    /// <summary>Pastas que nunca são a pasta de um jogo (lojas, motores e ferramentas).</summary>
    public static bool IsSkippedFolder(string folderName)
    {
        string n = folderName.ToLowerInvariant();
        return n.Length == 0 || n[0] is '$' or '.' || NotGameFolders.Contains(n)
            || n is "windows" or "windows.old" or "windowsapps" or "users" or "programdata" or "perflogs" or "recovery" or "msocache" or "system volume information"
                or "steamapps" or "node_modules" or "windows kits" or "windows defender" or "microsoft" or "dotnet" or "common files" or "package cache" or "drivers"
                or "onedrivetemp" or "intel" or "amd" or "nvidia" or "mb extreme" or "mbextreme" or "deliveryoptimization" or "$recycle.bin";
    }

    /// <summary>Pastas que guardam vários jogos ("Jogos", "Epic Games"...): nunca são a pasta de um jogo só.</summary>
    public static bool IsContainerFolder(string folderName) => folderName.ToLowerInvariant()
        is "games" or "jogos" or "jogo" or "game" or "steamlibrary" or "common" or "epic games" or "ea games" or "origin games" or "gog games" or "xboxgames" or "riot games" or "ubisoft"
        or "ubisoft game launcher" or "program files" or "program files (x86)" or "arquivos de programas" or "downloads" or "desktop" or "documents" or "programs";

    /// <summary>De qual loja veio, pela editora e pela pasta.</summary>
    public static GameLauncher LauncherOf(string? publisher, string path)
    {
        string p = Normalize(publisher ?? ""), f = path.ToLowerInvariant().Replace('/', '\\');
        if (f.Contains("\\steamapps\\")) return GameLauncher.Steam;
        if (f.Contains("\\xboxgames\\")) return GameLauncher.Xbox;
        if (p.Contains("electronic arts") || f.Contains("\\ea games\\") || f.Contains("\\origin games\\")) return GameLauncher.Ea;
        if (p.Contains("ubisoft") || f.Contains("\\ubisoft\\")) return GameLauncher.Ubisoft;
        if (p.Contains("blizzard") || p.Contains("activision")) return GameLauncher.BattleNet;
        if (p.Contains("riot games") || f.Contains("\\riot games\\")) return GameLauncher.Riot;
        if (f.Contains("\\epic games\\")) return GameLauncher.Epic;
        if (f.Contains("\\gog games\\") || f.Contains("\\gog galaxy\\games\\")) return GameLauncher.Gog;
        return GameLauncher.Pc;
    }

    public static string PathId(string installPath) => "pc:" + TrimPath(installPath).ToLowerInvariant();

    public static string TrimPath(string path) => path.Replace('/', '\\').Trim().Trim('"').TrimEnd('\\');

    /// <summary>A pasta (ou arquivo) está dentro da outra, ou é a mesma?</summary>
    public static bool IsInside(string path, string folder)
    {
        string p = TrimPath(path), f = TrimPath(folder);
        return f.Length > 3 && (p.Equals(f, StringComparison.OrdinalIgnoreCase) || p.StartsWith(f + "\\", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Junta o que cada fonte achou sem repetir: a mesma pasta, ou o mesmo nome com o mesmo executável, é um jogo só. Vale a primeira fonte.
    /// Quando o jogo já tinha sido adicionado à mão, o código antigo continua valendo (capa, tempo jogado e ajustes não se perdem).
    /// </summary>
    public static IReadOnlyList<GameCandidate> Merge(IEnumerable<GameCandidate> found, IReadOnlyList<InstalledGame> manual)
    {
        var result = new List<GameCandidate>();
        foreach (var c in found)
        {
            int at = result.FindIndex(r => Same(r.Game, c.Game));
            if (at < 0) { result.Add(c); continue; }
            // outra fonte confirma o que estava em dúvida, ou completa o executável
            var old = result[at];
            result[at] = new GameCandidate(old.Game with { ExeName = old.Game.ExeName ?? c.Game.ExeName, LaunchTarget = old.Game.LaunchTarget ?? c.Game.LaunchTarget }, old.Sure || c.Sure);
        }
        foreach (var m in manual)
        {
            int at = result.FindIndex(r => m.LaunchTarget is { } exe && r.Game.InstallPath.Length > 0 && IsInside(exe, r.Game.InstallPath));
            if (at < 0) { result.Add(new GameCandidate(m, true)); continue; }
            var g = result[at].Game;
            result[at] = new GameCandidate(g with { Id = m.Id, ExeName = m.ExeName ?? g.ExeName, LaunchTarget = g.LaunchTarget ?? m.LaunchTarget }, true);
        }
        return result;
    }

    private static bool Same(InstalledGame a, InstalledGame b)
    {
        if (a.Id.Equals(b.Id, StringComparison.OrdinalIgnoreCase)) return true;
        if (a.InstallPath.Length > 0 && b.InstallPath.Length > 0 && (IsInside(a.InstallPath, b.InstallPath) || IsInside(b.InstallPath, a.InstallPath))) return true;
        return a.ExeName is not null && a.ExeName.Equals(b.ExeName, StringComparison.OrdinalIgnoreCase) && Normalize(a.Name) == Normalize(b.Name);
    }

    // ------------------------------------------------------------ arquivos das lojas

    /// <summary>Lê o MicrosoftGame.config (Xbox / Game Pass). Null se não for de jogo.</summary>
    public static XboxGameInfo? ParseXboxConfig(string xml)
    {
        if (SafeXml(xml) is not { Root: { } root }) return null;
        var identity = Child(root, "Identity");
        string? name = identity?.Attribute("Name")?.Value;
        if (string.IsNullOrWhiteSpace(name)) return null;
        var exe = Child(root, "ExecutableList")?.Elements().FirstOrDefault(e => e.Name.LocalName == "Executable");
        string? file = exe?.Attribute("Name")?.Value;
        string? display = Child(root, "ShellVisuals")?.Attribute("DefaultDisplayName")?.Value;
        return new XboxGameInfo(name, identity!.Attribute("Publisher")?.Value ?? "",
            string.IsNullOrWhiteSpace(display) || display.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase) ? null : CleanName(display),
            file is null ? null : ExeGuesser.FileNameOf(file), exe?.Attribute("Id")?.Value ?? "Game");
    }

    /// <summary>Programa da Microsoft Store que usa a rede do Xbox: é jogo. Devolve o código do aplicativo e o executável.</summary>
    public static (bool XboxLive, string? AppId, string? ExeName) ParseAppxManifest(string xml)
    {
        if (SafeXml(xml) is not { Root: { } root }) return (false, null, null);
        var app = root.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application");
        bool live = root.Descendants().Any(e => e.Name.LocalName == "Protocol" && (e.Attribute("Name")?.Value ?? "").StartsWith("ms-xbl-", StringComparison.OrdinalIgnoreCase));
        string? exe = app?.Attribute("Executable")?.Value;
        return (live, app?.Attribute("Id")?.Value, exe is null ? null : ExeGuesser.FileNameOf(exe));
    }

    /// <summary>"Microsoft.MicrosoftSolitaireCollection" vira "Microsoft Solitaire Collection" (quando o Windows não informa o nome).</summary>
    public static string NameFromPackage(string packageName)
    {
        string last = packageName[(packageName.LastIndexOf('.') + 1)..];
        if (last.StartsWith("Microsoft", StringComparison.Ordinal) && last.Length > 9) last = "Microsoft " + last[9..];
        return Regex.Replace(last, @"(?<=[a-z0-9])(?=[A-Z])", " ").Trim();
    }

    /// <summary>Código da editora que o Windows usa no nome do pacote (SHA-256 do nome, em base 32).</summary>
    public static string PublisherId(string publisher)
    {
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        byte[] hash = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
        var bits = new StringBuilder();
        for (int i = 0; i < 8; i++) bits.Append(Convert.ToString(hash[i], 2).PadLeft(8, '0'));
        bits.Append('0');
        var sb = new StringBuilder();
        for (int i = 0; i < 65; i += 5) sb.Append(alphabet[Convert.ToInt32(bits.ToString(i, 5), 2)]);
        return sb.ToString();
    }

    public static string AppsFolderTarget(string identityName, string publisherId, string appId) => $"shell:AppsFolder\\{identityName}_{publisherId}!{appId}";

    /// <summary>Arquivo .GamingRoot da raiz do disco: diz em qual pasta o Xbox instala os jogos.</summary>
    public static string? ParseGamingRoot(byte[] data)
    {
        if (data.Length < 10 || data[0] != 'R' || data[1] != 'G' || data[2] != 'B' || data[3] != 'X') return null;
        string path = Encoding.Unicode.GetString(data, 8, (data.Length - 8) / 2 * 2).TrimEnd('\0');
        int end = path.IndexOf('\0');
        if (end >= 0) path = path[..end];
        return path.Length > 0 && !path.Contains("..", StringComparison.Ordinal) && !path.Contains(':') ? path : null;
    }

    /// <summary>Lê o __Installer\installerdata.xml dos jogos da EA.</summary>
    public static EaGameInfo? ParseEaInstaller(string xml)
    {
        if (SafeXml(xml) is not { Root: { } root }) return null;
        var titles = root.Descendants().Where(e => e.Name.LocalName is "gameTitle" or "title").ToList();
        string? title = titles.FirstOrDefault(e => (e.Attribute("locale")?.Value ?? "").Equals("pt_BR", StringComparison.OrdinalIgnoreCase))?.Value
            ?? titles.FirstOrDefault(e => (e.Attribute("locale")?.Value ?? "").Equals("en_US", StringComparison.OrdinalIgnoreCase))?.Value ?? titles.FirstOrDefault()?.Value;
        string? file = null;
        foreach (var l in root.Descendants().Where(e => e.Name.LocalName == "launcher"))
        {
            if (Child(l, "trial")?.Value.Trim() == "1") continue;
            string? path = Child(l, "filePath")?.Value;
            if (string.IsNullOrWhiteSpace(path)) continue;
            file = path[(path.LastIndexOf(']') + 1)..].TrimStart('\\', '/').Replace('/', '\\');
            break;
        }
        if (file is not null && (file.Contains("..", StringComparison.Ordinal) || file.Contains(':') || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))) file = null;
        return new EaGameInfo(string.IsNullOrWhiteSpace(title) ? null : CleanName(title), file);
    }

    /// <summary>Pasta de um jogo da Riot no arquivo product_settings.yaml.</summary>
    public static string? ParseRiotPath(string yaml)
    {
        var m = Regex.Match(yaml, @"^\s*product_install_full_path:\s*""?([^""\r\n]+)""?\s*$", RegexOptions.Multiline);
        return m.Success ? TrimPath(m.Groups[1].Value) : null;
    }

    /// <summary>"valorant.live" → ("valorant", "live", "VALORANT").</summary>
    public static (string Product, string Patchline, string Name)? RiotProduct(string folderName)
    {
        var parts = folderName.Split('.');
        if (parts.Length != 2 || !parts.All(p => p.Length > 0 && p.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))) return null;
        string? name = parts[0].ToLowerInvariant() switch
        {
            "valorant" => "VALORANT", "league_of_legends" => "League of Legends", "bacon" => "Legends of Runeterra", "lion" => "2XKO", _ => null,
        };
        return name is null ? null : (parts[0], parts[1], name);
    }

    /// <summary>Caminho do Riot Client no RiotClientInstalls.json.</summary>
    public static string? ParseRiotClient(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (string key in new[] { "rc_default", "rc_live" })
                if (doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } p) return TrimPath(p);
        }
        catch (JsonException) { }
        return null;
    }

    private static XElement? Child(XElement e, string name) => e.Elements().FirstOrDefault(x => x.Name.LocalName == name);

    // sem DTD nem endereços externos: o arquivo é de outro programa
    private static XDocument? SafeXml(string xml)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XDocument.Load(reader);
        }
        catch (XmlException) { return null; }
    }
}

/// <summary>Escolha automática da capa a partir do que a busca devolveu.</summary>
public static class CoverAuto
{
    /// <summary>Loja da Steam: só aceita o jogo de mesmo nome (capa errada é pior que ícone).</summary>
    public static CoverCandidate? PickSteam(string gameName, IReadOnlyList<CoverCandidate> list)
    {
        string name = GameDiscovery.Normalize(gameName);
        if (name.Length == 0) return null;
        string compact = name.Replace(" ", "");
        return list.FirstOrDefault(c => GameDiscovery.Normalize(c.Name) == name)
            ?? list.FirstOrDefault(c => GameDiscovery.Normalize(c.Name).Replace(" ", "") == compact);
    }

    /// <summary>Busca na internet: imagem em pé cujo título traz todas as palavras do nome do jogo.</summary>
    public static CoverCandidate? PickWeb(string gameName, IReadOnlyList<CoverCandidate> list)
    {
        var words = GameDiscovery.Normalize(gameName).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        bool Match(CoverCandidate c)
        {
            var title = GameDiscovery.Normalize(c.Name).Split(' ').ToHashSet();
            return words.All(title.Contains) || string.Concat(title).Contains(string.Concat(words), StringComparison.Ordinal);
        }
        bool Portrait(CoverCandidate c) => c.Width > 0 && c.Height > c.Width * 1.15;
        return list.FirstOrDefault(c => Match(c) && Portrait(c)) ?? list.FirstOrDefault(c => Match(c) && c.Width == 0);
    }

    /// <summary>Procura e guarda a capa sozinho. Devolve o arquivo, ou null se nada confiável apareceu.</summary>
    public static async Task<string?> FetchAsync(HttpClient http, string gameName, string folder, string gameId, CancellationToken stop = default)
    {
        if (PickSteam(gameName, await CoverSearch.SearchAsync(http, gameName, stop)) is { } steam
            && await CoverSearch.SaveCustomAsync(http, steam, folder, gameId, stop) is { } file) return file;
        return PickWeb(gameName, await WebCoverSearch.SearchAsync(http, gameName, stop)) is { } web
            ? await CoverSearch.SaveCustomAsync(http, web, folder, gameId, stop) : null;
    }
}
