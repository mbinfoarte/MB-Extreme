using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using MBExtreme.Core.Windows;

namespace MBExtreme.Core.Apps;

public sealed record WingetApp(string Name, string Id, string Version, string Available);

public sealed record CatalogApp(string Id, string Title, string Description, string Category = "Utilitários");

/// <summary>Atualiza e instala programas pelo winget, o instalador de pacotes da própria Microsoft.</summary>
[SupportedOSPlatform("windows")]
public static class WingetService
{
    private static readonly Regex SafeId = new(@"^[A-Za-z0-9][A-Za-z0-9.\-_+]*$");

    /// <summary>Programas comuns que dá para instalar com um clique.</summary>
    public static IReadOnlyList<CatalogApp> Catalog { get; } = new CatalogApp[]
    {
        new("Valve.Steam", "Steam", "Loja e biblioteca de jogos.", "Jogos"),
        new("EpicGames.EpicGamesLauncher", "Epic Games Launcher", "Loja de jogos da Epic.", "Jogos"),
        new("Discord.Discord", "Discord", "Voz e texto para jogar em grupo.", "Jogos"),
        new("OBSProject.OBSStudio", "OBS Studio", "Gravação e transmissão de tela.", "Gravação"),
        new("Google.Chrome", "Google Chrome", "Navegador.", "Internet"),
        new("Mozilla.Firefox", "Firefox", "Navegador.", "Internet"),
        new("VideoLAN.VLC", "VLC", "Player de vídeo e música.", "Mídia"),
        new("7zip.7zip", "7-Zip", "Compactador de arquivos."),
        new("Notepad++.Notepad++", "Notepad++", "Editor de texto."),
        new("Microsoft.PowerToys", "PowerToys", "Utilitários da Microsoft para o Windows."),
        new("Guru3D.Afterburner", "MSI Afterburner", "Overclock e monitoramento de placa de vídeo.", "Hardware"),
        new("CPUID.CPU-Z", "CPU-Z", "Informações detalhadas da CPU.", "Hardware"),
        new("TechPowerUp.GPU-Z", "GPU-Z", "Informações detalhadas da placa de vídeo.", "Hardware"),
        new("REALiX.HWiNFO", "HWiNFO", "Sensores e informações de hardware.", "Hardware"),
        new("Intel.IntelDriverAndSupportAssistant", "Intel Driver & Support Assistant", "Atualiza drivers de componentes Intel.", "Hardware"),
    };

    public static bool IsValidId(string id) => SafeId.IsMatch(id);

    public static bool IsAvailable()
    {
        try { return Shell.RunUtf8("winget.exe", "--version").ExitCode == 0; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>O programa aparece na lista de instalados do winget?</summary>
    public static bool IsInstalled(string id)
    {
        if (!IsValidId(id)) return false;
        try
        {
            var result = Shell.RunUtf8("winget.exe", "list", "--id", id, "-e", "--accept-source-agreements", "--disable-interactivity");
            return result.ExitCode == 0 && result.Output.Contains(id, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Dos ids informados, quais já estão instalados (uma chamada só ao winget).</summary>
    public static ISet<string> InstalledOf(IEnumerable<string> ids)
    {
        try
        {
            var result = Shell.RunUtf8("winget.exe", "list", "--accept-source-agreements", "--disable-interactivity");
            return AppCatalog.IdsIn(result.Output, ids);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new HashSet<string>();
        }
    }

    public static IReadOnlyList<WingetApp> Upgradable()
    {
        var result = Shell.RunUtf8("winget.exe", "upgrade", "--accept-source-agreements", "--disable-interactivity");
        return ParseUpgradeTable(result.Output);
    }

    /// <summary>
    /// Lê a tabela do "winget upgrade". As colunas são descobertas pela posição das palavras do cabeçalho,
    /// por isso funciona em qualquer idioma. Termina na linha em branco ou no resumo.
    /// </summary>
    public static IReadOnlyList<WingetApp> ParseUpgradeTable(string output)
    {
        var lines = output.Replace("\r", "").Split('\n');
        int separator = Array.FindIndex(lines, l => l.Length >= 10 && l.All(c => c == '-'));
        if (separator < 1) return Array.Empty<WingetApp>();

        string header = lines[separator - 1];
        var starts = Regex.Matches(header, @"\S+").Select(m => m.Index).ToList();
        if (starts.Count < 4) return Array.Empty<WingetApp>();

        string Cut(string line, int column)
        {
            int from = Math.Min(starts[column], line.Length);
            int to = column + 1 < starts.Count ? Math.Min(starts[column + 1], line.Length) : line.Length;
            return line[from..to].Trim();
        }

        var apps = new List<WingetApp>();
        for (int i = separator + 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line) || char.IsDigit(line.TrimStart()[0]) && line.Contains(' ') && !line.Contains("  ")) break;
            if (line.Length < starts[1]) continue;

            string id = Cut(line, 1);
            if (!IsValidId(id)) continue;
            apps.Add(new WingetApp(Cut(line, 0), id, Cut(line, 2), Cut(line, 3)));
        }

        return apps;
    }

    private static (bool Ok, string Message) Run(string verb, string id)
    {
        if (!IsValidId(id)) throw new ArgumentException("Identificador de programa inválido.", nameof(id));
        var result = Shell.RunUtf8("winget.exe", verb, "--id", id, "-e", "--silent",
            "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity");
        string tail = string.Join(" ", result.Output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(2));
        return (result.ExitCode == 0, tail);
    }

    /// <summary>Resultado do winget com a mensagem em português (pelo código de saída) e se pede reinício.</summary>
    public sealed record WingetResult(bool Ok, int ExitCode, string Message, bool RebootRequired);

    /// <summary>
    /// Argumentos do winget para instalar ou atualizar. Na instalação a origem vai escrita (winget ou Microsoft Store):
    /// ele não precisa procurar nas duas, o que economiza alguns segundos por programa.
    /// </summary>
    public static IReadOnlyList<string> Arguments(string verb, string id, string arch = "", bool store = false)
    {
        if (!IsValidId(id)) throw new ArgumentException("Identificador de programa inválido.", nameof(id));
        if (arch is not ("" or "x86" or "x64")) throw new ArgumentException("Versão inválida.", nameof(arch));
        var args = new List<string> { verb, "--id", id, "-e", "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity" };
        if (verb == "install") { args.Add("--source"); args.Add(store ? "msstore" : "winget"); }
        if (arch.Length > 0) { args.Add("--architecture"); args.Add(arch); }
        return args;
    }

    /// <summary>
    /// Roda o winget. Com <paramref name="progress"/>, usa um console oculto para acompanhar o download e a instalação;
    /// se o Windows for antigo ou o console não abrir, roda do jeito simples (sem porcentagem).
    /// </summary>
    private static WingetResult RunDetailed(string verb, string id, string arch = "", bool store = false, Action<InstallProgress>? progress = null)
    {
        var args = Arguments(verb, id, arch, store);
        (int ExitCode, string Output)? tracked = null;
        if (progress is not null && PseudoConsole.IsSupported)
        {
            try { tracked = RunTracked(args, id, progress); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or EntryPointNotFoundException) { }
        }
        if (tracked is null)
        {
            progress?.Invoke(new InstallProgress(InstallPhase.Preparing, Detail: "Baixando e instalando (sem porcentagem neste Windows)..."));
            var plain = Shell.RunUtf8("winget.exe", args.ToArray());
            tracked = (plain.ExitCode, plain.Output);
        }
        var result = (tracked.Value.ExitCode, tracked.Value.Output);
        var (ok, message, reboot) = WingetErrors.Explain(result.ExitCode, verb == "upgrade");
        string tail = string.Join(" ", result.Output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(1));
        return new WingetResult(ok, result.ExitCode, ok || tail.Length == 0 ? message : $"{message} ({tail})", reboot);
    }

    [SupportedOSPlatform("windows10.0.17763")]
    private static (int, string) RunTracked(IReadOnlyList<string> args, string id, Action<InstallProgress> progress)
    {
        const short columns = 200, rows = 60;   // largo, para nenhuma linha quebrar no meio
        var screen = new VtScreen(columns, rows);
        var reader = new WingetProgressReader(id);
        InstallProgress? last = null;
        object gate = new();
        void Report(string text)
        {
            InstallProgress now;
            lock (gate)
            {
                screen.Write(text);
                now = reader.Read(screen.Lines, DateTimeOffset.Now);
                if (last is not null && last.Phase == now.Phase && Math.Abs((last.Percent ?? -1) - (now.Percent ?? -1)) < 0.5) return;   // só quando muda de verdade
                last = now;
            }
            progress(now);
        }
        int code = PseudoConsole.Run("winget.exe", args, columns, rows, Report);
        lock (gate) return (code, screen.AllText);
    }

    public static WingetResult UpgradeDetailed(string id, Action<InstallProgress>? progress = null) => RunDetailed("upgrade", id, progress: progress);

    public static WingetResult InstallDetailed(string id, string arch = "", bool store = false, Action<InstallProgress>? progress = null) =>
        RunDetailed("install", id, arch, store, progress);

    public static (bool Ok, string Message) Upgrade(string id) => Run("upgrade", id);

    public static (bool Ok, string Message) Install(string id) => Run("install", id);
}
