using System.Runtime.Versioning;
using Microsoft.Win32;

namespace MBExtreme.Core.Games;

/// <summary>Procura jogos no PC inteiro (só leitura): lojas, programas instalados, jogos do Windows e pastas dos discos; junta com os adicionados à mão.</summary>
[SupportedOSPlatform("windows")]
public static class GameScanner
{
    /// <summary>Passos mostrados na tela "Onde estou procurando".</summary>
    public static IReadOnlyList<string> Steps { get; } = new[]
    {
        "Steam", "Epic Games", "GOG", "Ubisoft", "Riot", "Xbox e Game Pass", "Microsoft Store e Windows", "EA, Battle.net e programas instalados", "Pastas dos seus discos",
    };

    /// <summary>
    /// Procura jogos no PC inteiro, de qualquer loja ou sem loja nenhuma. Só lê. <paramref name="disks"/> = também olha as pastas dos discos
    /// (mais demorado). <paramref name="step"/> recebe o passo que começou e quantos itens já foram achados.
    /// </summary>
    public static IReadOnlyList<GameCandidate> Scan(GameLibraryStore store, bool disks = true, Action<int, int>? step = null, CancellationToken stop = default)
    {
        var found = new List<GameCandidate>();
        void Run(int index, Func<IEnumerable<GameCandidate>> source)
        {
            stop.ThrowIfCancellationRequested();
            step?.Invoke(index, found.Count);
            // item por item: um registro estragado não derruba os jogos já lidos da mesma loja
            try { foreach (var c in source()) found.Add(c); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException) { }
        }
        static IEnumerable<GameCandidate> Sure(IEnumerable<InstalledGame> games) => games.Select(g => new GameCandidate(g, true));

        Run(0, () => Sure(SteamGames()));
        Run(1, () => Sure(EpicGames()));
        Run(2, () => Sure(GogGames()));
        Run(3, () => Sure(UbisoftGames()));
        Run(4, () => Sure(RiotGames()));
        Run(5, () => Sure(XboxGames()));
        Run(6, () => Sure(StoreGames()));
        Run(7, () => ProgramGames().Concat(WindowsKnownGames()));
        if (disks) Run(8, () => DiskGames(found.Select(f => f.Game.InstallPath).Where(p => p.Length > 0).ToList(), stop));
        step?.Invoke(Steps.Count, found.Count);

        var manual = store.ManualGames().Where(m => File.Exists(m.ExePath))
            .Select(m => new InstalledGame(GameLibraryStore.ManualId(m.ExePath), m.Name, GameLauncher.Manual, Path.GetDirectoryName(m.ExePath) ?? "", Path.GetFileName(m.ExePath), m.ExePath))
            .ToList();
        return GameDiscovery.Merge(found, manual)
            .Select(c => c.Game.ExeName is null ? c with { Game = c.Game with { ExeName = GuessExe(c.Game, store) } } : c)
            .ToList();
    }

    /// <summary>Procura sem olhar os discos, mas sem perder o que a última procura completa achou neles (se a pasta ainda existe).</summary>
    public static IReadOnlyList<GameCandidate> ScanQuick(GameLibraryStore store, CancellationToken stop = default)
    {
        var fresh = Scan(store, disks: false, stop: stop).ToList();
        var doubts = store.Doubts().Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var old = store.Found().Concat(store.Doubts()).Where(g => g.Launcher != GameLauncher.Manual
            && (g.Id.StartsWith("pc:", StringComparison.Ordinal) || g.Id.StartsWith("manual:", StringComparison.Ordinal)) && Directory.Exists(g.InstallPath));
        return GameDiscovery.Merge(old.Select(g => new GameCandidate(g, !doubts.Contains(g.Id))).Concat(fresh), Array.Empty<InstalledGame>());
    }

    private static string? GuessExe(InstalledGame game, GameLibraryStore store)
    {
        string? saved = store.Get(game.Id).ExeName;
        if (ExeGuesser.IsValidExeName(saved)) return saved;
        try
        {
            return Directory.Exists(game.InstallPath) ? ExeGuesser.Pick(ExeFiles(game.InstallPath)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Pasta de instalação da Steam (para achar as capas já guardadas por ela).</summary>
    public static string SteamPath()
    {
        string? steam = ReadSteamPath();
        if (string.IsNullOrWhiteSpace(steam)) steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        return steam.Replace('/', '\\');
    }

    private static string? ReadSteamPath()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    private static IEnumerable<InstalledGame> SteamGames()
    {
        string? steam = ReadSteamPath();
        if (string.IsNullOrWhiteSpace(steam)) steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        steam = steam.Replace('/', '\\');
        string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        var libraries = new List<string> { steam };
        if (File.Exists(vdf)) libraries.AddRange(GameParsers.SteamLibraryFolders(File.ReadAllText(vdf)).Select(p => p.Replace("\\\\", "\\")));

        foreach (string library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (string file in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                InstalledGame? game = null;
                try { game = GameParsers.SteamManifest(File.ReadAllText(file), library); }
                catch (IOException) { }
                if (game is not null) yield return game;
            }
        }
    }

    private static IEnumerable<InstalledGame> EpicGames()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(folder)) yield break;
        foreach (string file in Directory.EnumerateFiles(folder, "*.item"))
        {
            InstalledGame? game = null;
            try { game = GameParsers.EpicManifest(File.ReadAllText(file)); }
            catch (IOException) { }
            if (game is not null) yield return game;
        }
    }

    private static IEnumerable<InstalledGame> GogGames()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var games = root.OpenSubKey(@"SOFTWARE\GOG.com\Games");
        if (games is null) yield break;
        foreach (string id in games.GetSubKeyNames())
        {
            using var key = games.OpenSubKey(id);
            string? name = key?.GetValue("gameName") as string;
            string? path = key?.GetValue("path") as string;
            string? exe = key?.GetValue("exe") as string;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;
            yield return new InstalledGame("gog:" + id, name, GameLauncher.Gog, path,
                string.IsNullOrWhiteSpace(exe) ? null : Path.GetFileName(exe), string.IsNullOrWhiteSpace(exe) ? null : exe);
        }
    }

    private static List<(string, long)> ExeFiles(string folder)
    {
        var files = new List<(string, long)>();
        foreach (string exe in Directory.EnumerateFiles(folder, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true }).Take(400))
        {
            // só o caminho dentro do jogo conta: "D:\\Setup\\Jogo\\jogo.exe" não pode ser descartado por causa da pasta de fora
            try { files.Add((Path.GetRelativePath(folder, exe), new FileInfo(exe).Length)); } catch (IOException) { }
        }
        return files;
    }

    // ------------------------------------------------------------ outras lojas

    private static IEnumerable<InstalledGame> UbisoftGames()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var installs = root.OpenSubKey(@"SOFTWARE\Ubisoft\Launcher\Installs");
        if (installs is null) yield break;
        foreach (string id in installs.GetSubKeyNames().Where(x => x.Length > 0 && x.All(char.IsDigit)))
        {
            using var key = installs.OpenSubKey(id);
            if (key?.GetValue("InstallDir") is not string dir || !Directory.Exists(dir)) continue;
            dir = GameDiscovery.TrimPath(dir);
            using var un = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install " + id);
            string name = GameDiscovery.CleanName(un?.GetValue("DisplayName") as string ?? Path.GetFileName(dir));
            yield return new InstalledGame("ubisoft:" + id, name, GameLauncher.Ubisoft, dir, null, $"uplay://launch/{id}/0");
        }
    }

    private static IEnumerable<InstalledGame> RiotGames()
    {
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games");
        string meta = Path.Combine(data, "Metadata"), clients = Path.Combine(data, "RiotClientInstalls.json");
        if (!Directory.Exists(meta)) yield break;
        string? client = File.Exists(clients) ? GameDiscovery.ParseRiotClient(File.ReadAllText(clients)) : null;
        foreach (string folder in Directory.EnumerateDirectories(meta))
        {
            string id = Path.GetFileName(folder);
            if (GameDiscovery.RiotProduct(id) is not { } p) continue;
            string settings = Path.Combine(folder, id + ".product_settings.yaml");
            string? path = File.Exists(settings) ? GameDiscovery.ParseRiotPath(File.ReadAllText(settings)) : null;
            if (path is null || !Directory.Exists(path)) continue;
            yield return new InstalledGame("riot:" + id.ToLowerInvariant(), p.Name, GameLauncher.Riot, path, null, client,
                LaunchArguments: client is null ? null : $"--launch-product={p.Product} --launch-patchline={p.Patchline}");
        }
    }

    private static IEnumerable<string> FixedDrives() =>
        DriveInfo.GetDrives().Where(d => { try { return d.DriveType == DriveType.Fixed && d.IsReady; } catch (IOException) { return false; } }).Select(d => d.RootDirectory.FullName);

    private static IEnumerable<InstalledGame> XboxGames()
    {
        foreach (string drive in FixedDrives())
        {
            string? custom = null;
            try
            {
                string marker = Path.Combine(drive, ".GamingRoot");
                if (File.Exists(marker)) custom = GameDiscovery.ParseGamingRoot(File.ReadAllBytes(marker));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            foreach (string name in new[] { custom, "XboxGames" }.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string root = Path.Combine(drive, name.TrimStart('\\'));
                if (!Directory.Exists(root)) continue;
                foreach (string folder in SafeDirs(root))
                    if (XboxGame(folder) is { } game) yield return game;
            }
        }
    }

    private static InstalledGame? XboxGame(string folder)
    {
        string content = Directory.Exists(Path.Combine(folder, "Content")) ? Path.Combine(folder, "Content") : folder;
        string config = Path.Combine(content, "MicrosoftGame.config");
        try
        {
            if (!File.Exists(config) || GameDiscovery.ParseXboxConfig(File.ReadAllText(config)) is not { } info) return null;
            string manifest = Path.Combine(content, "AppxManifest.xml");
            string app = File.Exists(manifest) ? GameDiscovery.ParseAppxManifest(File.ReadAllText(manifest)).AppId ?? info.AppId : info.AppId;
            return new InstalledGame("xbox:" + info.IdentityName.ToLowerInvariant(), info.DisplayName ?? GameDiscovery.CleanName(Path.GetFileName(folder)), GameLauncher.Xbox, content, info.ExeName,
                GameDiscovery.AppsFolderTarget(info.IdentityName, GameDiscovery.PublisherId(info.Publisher), app));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Jogos da Microsoft Store e os que vêm com o Windows (Paciência, Minecraft Bedrock...).</summary>
    private static IEnumerable<InstalledGame> StoreGames()
    {
        const string packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        using var root = Registry.CurrentUser.OpenSubKey(packages);
        if (root is null) yield break;
        foreach (string full in root.GetSubKeyNames())
        {
            // Nome_Versão_Arquitetura_Recurso_Editora; pacotes de idioma e de escala têm recurso preenchido
            var parts = full.Split('_');
            if (parts.Length != 5 || parts[3].Length > 0) continue;
            InstalledGame? game = null;
            try
            {
                using var key = root.OpenSubKey(full);
                if (key?.GetValue("PackageRootFolder") is not string folder) continue;
                string manifest = Path.Combine(folder, "AppxManifest.xml");
                bool known = GameDiscovery.IsStoreGame(parts[0]);
                bool config = File.Exists(Path.Combine(folder, "MicrosoftGame.config"));
                if (!File.Exists(manifest)) continue;
                var info = GameDiscovery.ParseAppxManifest(File.ReadAllText(manifest));
                if (info.AppId is null || !(known || config || info.XboxLive)) continue;
                string raw = key.GetValue("DisplayName") as string ?? "";
                string name = GameDiscovery.CleanName(raw.StartsWith("@{", StringComparison.Ordinal) ? ResolveIndirect(raw) ?? "" : raw);
                if (name.Length == 0 || name.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase)) name = GameDiscovery.NameFromPackage(parts[0]);
                if (GameDiscovery.IsNotGameName(name)) continue;
                game = new InstalledGame("ms:" + parts[0].ToLowerInvariant(), name, GameLauncher.MicrosoftStore, folder, info.ExeName,
                    GameDiscovery.AppsFolderTarget(parts[0], parts[4], info.AppId));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { }
            if (game is not null) yield return game;
        }
    }

    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, System.Text.StringBuilder output, int size, IntPtr reserved);

    private static string? ResolveIndirect(string source)
    {
        var sb = new System.Text.StringBuilder(512);
        return SHLoadIndirectString(source, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : null;
    }

    // ------------------------------------------------------------ programas instalados e lista do Windows

    private static IEnumerable<InstalledProgram> Programs()
    {
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(path);
            if (list is null) continue;
            foreach (string id in list.GetSubKeyNames())
            {
                InstalledProgram? p = null;
                try
                {
                    using var key = list.OpenSubKey(id);
                    if (key?.GetValue("DisplayName") is not string name || key.GetValue("SystemComponent") is 1) continue;
                    string icon = (key.GetValue("DisplayIcon") as string ?? "").Split(',')[0].Trim('"', ' ');
                    string dir = GameDiscovery.TrimPath(key.GetValue("InstallLocation") as string ?? "");
                    if (dir.Length == 0 && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) dir = Path.GetDirectoryName(icon) ?? "";
                    p = new InstalledProgram(id, name, key.GetValue("Publisher") as string ?? "", dir, icon);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { }
                if (p is not null) yield return p;
            }
        }
    }

    // a pasta raiz do disco, Arquivos de Programas e a do Windows não são a pasta de um programa
    private static bool IsUsableFolder(string dir)
    {
        if (dir.Length <= 3 || !Directory.Exists(dir)) return false;
        foreach (var special in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.UserProfile })
            if (dir.Equals(GameDiscovery.TrimPath(Environment.GetFolderPath(special)), StringComparison.OrdinalIgnoreCase)) return false;
        return !GameDiscovery.IsContainerFolder(Path.GetFileName(dir)) && !GameDiscovery.IsInside(dir, Environment.GetFolderPath(Environment.SpecialFolder.Windows));
    }

    private static IEnumerable<GameCandidate> ProgramGames()
    {
        foreach (var p in Programs())
        {
            if (!IsUsableFolder(p.InstallPath) || GameDiscovery.IsNotGameName(p.Name)) continue;
            var c = FromFolder(p.InstallPath, p.Name, p.Publisher, windowsSaysGame: false);
            if (c is not null) yield return c;
        }
    }

    /// <summary>Programas que o próprio Windows já tratou como jogo (Barra de Jogos).</summary>
    private static IEnumerable<GameCandidate> WindowsKnownGames()
    {
        using var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
        if (root is null) yield break;
        foreach (string id in root.GetSubKeyNames())
        {
            string? exe;
            using (var key = root.OpenSubKey(id)) exe = key?.GetValue("MatchedExeFullPath") as string;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) continue;
            string dir = RootOfExe(exe);
            if (!IsUsableFolder(dir) || GameDiscovery.IsSkippedFolder(Path.GetFileName(dir))) continue;
            string? title = null;
            try { title = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductName; } catch (FileNotFoundException) { }
            var c = FromFolder(dir, NameOf(title, dir), null, windowsSaysGame: true, Path.GetFileName(exe));
            if (c is not null) yield return c;
        }
    }

    /// <summary>De "Jogo\Projeto\Binaries\Win64\x.exe" sobe até "Jogo".</summary>
    private static string RootOfExe(string exe)
    {
        string dir = Path.GetDirectoryName(exe) ?? "";
        for (int i = 0; i < 3; i++)
        {
            string name = Path.GetFileName(dir).ToLowerInvariant();
            if (name is not ("win64" or "win32" or "wingdk" or "binaries" or "bin" or "x64" or "x86" or "game" or "content")) break;
            string? up = Path.GetDirectoryName(dir);
            if (up is null || up.Length <= 3) break;
            // Unreal: Binaries fica dentro do projeto, que fica dentro do jogo
            dir = name == "binaries" && Path.GetDirectoryName(up) is { Length: > 3 } above && Directory.Exists(Path.Combine(above, "Engine")) ? above : up;
        }
        return dir;
    }

    private static string NameOf(string? productName, string folder)
    {
        string clean = GameDiscovery.CleanName(productName ?? "");
        // nomes genéricos do motor não dizem qual é o jogo
        return clean.Length is < 3 or > 60 || GameDiscovery.Normalize(clean) is "unreal engine" or "bootstrappackagedgame" or "unity" || clean.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)
            ? GameDiscovery.CleanName(Path.GetFileName(folder).Replace('_', ' ')) : clean;
    }

    /// <summary>Examina uma pasta e decide se é jogo. Null = não é.</summary>
    private static GameCandidate? FromFolder(string folder, string name, string? publisher, bool windowsSaysGame, string? exeName = null)
    {
        try
        {
            folder = GameDiscovery.TrimPath(folder);
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
            bool files = GameDiscovery.HasGameFiles(Directory.EnumerateFileSystemEntries(folder, "*", options).Take(6000).Select(p => Path.GetRelativePath(folder, p)));
            string? picked = exeName;
            var exes = ExeFiles(folder);
            if (picked is null) picked = ExeGuesser.Pick(exes);
            if (picked is null) return null;
            string? launch = exes.Select(e => e.Item1).FirstOrDefault(e => ExeGuesser.FileNameOf(e).Equals(picked, StringComparison.OrdinalIgnoreCase));

            string installer = Path.Combine(folder, "__Installer", "installerdata.xml");
            bool ea = File.Exists(installer);
            if (ea && GameDiscovery.ParseEaInstaller(File.ReadAllText(installer)) is { } info)
            {
                name = info.Title ?? name;
                if (info.LauncherFile is { } l && File.Exists(Path.Combine(folder, l))) launch = l;
            }
            var verdict = GameDiscovery.Classify(name, publisher, picked, files, windowsSaysGame);
            if (verdict == GameVerdict.Nao) return null;
            string title = GameDiscovery.CleanName(name);
            return new GameCandidate(new InstalledGame(GameDiscovery.PathId(folder), title, ea ? GameLauncher.Ea : GameDiscovery.LauncherOf(publisher, folder), folder, picked,
                launch is null ? null : Path.Combine(folder, launch)), verdict == GameVerdict.Jogo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return null; }
    }

    // ------------------------------------------------------------ pastas dos discos

    private static IEnumerable<string> SafeDirs(string folder)
    {
        try
        {
            // sem atalhos de pasta (junções): evita voltas sem fim
            return Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System }).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return Array.Empty<string>(); }
    }

    /// <summary>Olha as pastas de todos os discos (até 4 níveis) atrás de arquivos que só jogos têm. Para depois de 25 mil pastas.</summary>
    private static IEnumerable<GameCandidate> DiskGames(IReadOnlyList<string> known, CancellationToken stop)
    {
        var queue = new Queue<(string Path, int Left)>();
        foreach (string drive in FixedDrives()) queue.Enqueue((drive, 4));
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (string extra in new[] { Path.Combine(profile, "Desktop"), Path.Combine(profile, "Downloads"), Path.Combine(profile, "Documents"), Path.Combine(profile, "Games"), Path.Combine(local, "Programs"), Path.Combine(local, "Roblox", "Versions") })
            if (Directory.Exists(extra)) queue.Enqueue((extra, 3));

        int visited = 0;
        while (queue.Count > 0 && visited < 25000)
        {
            stop.ThrowIfCancellationRequested();
            var (folder, left) = queue.Dequeue();
            foreach (string dir in SafeDirs(folder))
            {
                visited++;
                if (GameDiscovery.IsSkippedFolder(Path.GetFileName(dir)) || known.Any(k => GameDiscovery.IsInside(dir, k))) continue;
                if (LooksLikeGameRoot(dir))
                {
                    if (FromFolder(dir, NameFromFolder(dir), null, windowsSaysGame: false) is { } c) yield return c;
                    continue;   // dentro de um jogo não há outro
                }
                if (left > 1) queue.Enqueue((dir, left - 1));
            }
        }
    }

    /// <summary>Olhada rápida, só no primeiro nível: a pasta tem cara de jogo?</summary>
    private static bool LooksLikeGameRoot(string dir)
    {
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true };
            var names = Directory.EnumerateFileSystemEntries(dir, "*", options).Take(500).Select(p => Path.GetFileName(p)!).ToList();
            if (GameDiscovery.HasGameFiles(names)) return true;
            if (names.Contains("__Installer", StringComparer.OrdinalIgnoreCase) && File.Exists(Path.Combine(dir, "__Installer", "installerdata.xml"))) return true;
            if (names.Any(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && GameTitles.Find(null, n) is not null)) return true;
            // Unreal: Engine\Binaries ao lado do projeto
            return names.Contains("Engine", StringComparer.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(dir, "Engine", "Binaries"))
                && names.Any(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private static string NameFromFolder(string dir)
    {
        string folder = Path.GetFileName(dir);
        // "Roblox\\Versions\\version-abc": o nome está no executável conhecido
        if (folder.StartsWith("version-", StringComparison.OrdinalIgnoreCase) && dir.Contains("Roblox", StringComparison.OrdinalIgnoreCase)) return "Roblox";
        return folder.Replace('_', ' ');
    }
}
