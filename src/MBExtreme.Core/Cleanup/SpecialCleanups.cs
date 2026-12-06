using System.Globalization;
using System.Runtime.InteropServices;
using MBExtreme.Core.Windows;

namespace MBExtreme.Core.Cleanup;

/// <summary>
/// Limpezas que usam as ferramentas do próprio Windows: Lixeira (API do Windows), restos de atualizações (DISM, sem /ResetBase),
/// instalação temporária do Windows (Limpeza de Disco), versões antigas de drivers (pnputil, sem forçar: driver em uso fica) e
/// cache de fontes (para o serviço, apaga e liga de novo).
/// </summary>
public static class SpecialCleanups
{
    public static string SystemDrive => (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');

    public static CleanupItem Scan(CleanupCategory c)
    {
        if (!OperatingSystem.IsWindows()) return new CleanupItem(c, 0, 0);
        try
        {
            return c.Special switch
            {
                SpecialCleanup.RecycleBin => RecycleBinSize(c),
                SpecialCleanup.ComponentStore => new CleanupItem(c, -1, 0),
                SpecialCleanup.OldWindowsSetup => FolderItem(c, SetupFolders()),
                SpecialCleanup.OldDrivers => DriversItem(c),
                _ => new CleanupItem(c, 0, 0),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new CleanupItem(c, 0, 0);
        }
    }

    public static CleanupResult Clean(CleanupCategory c, DateTime nowUtc, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return new CleanupResult(0, 0, 0);
        switch (c.Special)
        {
            case SpecialCleanup.RecycleBin:
            {
                var before = RecycleBinSize(c);
                int hr = SHEmptyRecycleBinW(IntPtr.Zero, null, 1 | 2 | 4);   // sem perguntar, sem janela, sem som
                return hr == 0 ? new CleanupResult(before.Bytes, before.Files, 0) : new CleanupResult(0, 0, before.Files);
            }
            case SpecialCleanup.ComponentStore:
                return ByFreeSpace(() => Shell.Run("DISM.exe", "/Online", "/Cleanup-Image", "/StartComponentCleanup"));
            case SpecialCleanup.OldWindowsSetup:
                return ByFreeSpace(RunDiskCleanupForSetupFiles);
            case SpecialCleanup.OldDrivers:
            {
                long freed = 0;
                int deleted = 0, skipped = 0;
                foreach (var d in OldDrivers.Pick(OldDrivers.Read()))
                {
                    ct.ThrowIfCancellationRequested();
                    var (code, _, _) = Shell.Run("pnputil.exe", "/delete-driver", d.PublishedName);   // sem /force: driver em uso não sai
                    if (code == 0) { freed += d.Bytes; deleted++; } else skipped++;
                }
                return new CleanupResult(freed, deleted, skipped);
            }
            case SpecialCleanup.FontCache:
            {
                Shell.Run("net.exe", "stop", "FontCache", "/y");
                Shell.Run("net.exe", "stop", "FontCache3.0.0.0", "/y");
                try { return CleanupService.CleanFiles(c, nowUtc, ct); }
                finally
                {
                    Shell.Run("net.exe", "start", "FontCache");
                }
            }
            default:
                return CleanupService.CleanFiles(c, nowUtc, ct);
        }
    }

    /// <summary>Mede o que a ferramenta do Windows liberou pela diferença de espaço livre no disco do sistema.</summary>
    private static CleanupResult ByFreeSpace(Func<(int ExitCode, string Output, string Error)> run)
    {
        long before = FreeSpace();
        var (code, _, _) = run();
        long freed = Math.Max(0, FreeSpace() - before);
        return new CleanupResult(freed, code == 0 ? 1 : 0, code == 0 ? 0 : 1);
    }

    private static long FreeSpace()
    {
        try { return new DriveInfo(SystemDrive + "\\").AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return 0; }
    }

    public static IReadOnlyList<string> SetupFolders() =>
        new[] { SystemDrive + "\\$WINDOWS.~BT", SystemDrive + "\\$WINDOWS.~WS" };

    private static CleanupItem FolderItem(CleanupCategory c, IEnumerable<string> folders)
    {
        long bytes = 0;
        int files = 0;
        foreach (string folder in folders)
        {
            var (b, f) = FolderSize(folder);
            bytes += b;
            files += f;
        }
        return new CleanupItem(c, bytes, files);
    }

    public static (long Bytes, int Files) FolderSize(string folder)
    {
        if (!Directory.Exists(folder)) return (0, 0);
        long bytes = 0;
        int files = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
            {
                try { bytes += file.Length; files++; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (bytes, files);
    }

    /// <summary>Limpeza de Disco do Windows só com "Arquivos temporários de instalação do Windows" marcado (perfil 4321, apagado depois).</summary>
    private static (int, string, string) RunDiskCleanupForSetupFiles()
    {
        const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Temporary Setup Files";
        if (!OperatingSystem.IsWindows()) return (1, "", "");
        Microsoft.Win32.Registry.SetValue(key, "StateFlags4321", 2, Microsoft.Win32.RegistryValueKind.DWord);
        try { return Shell.Run("cleanmgr.exe", "/sagerun:4321"); }
        finally
        {
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Temporary Setup Files", true);
                k?.DeleteValue("StateFlags4321", false);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }
    }

    private static CleanupItem DriversItem(CleanupCategory c)
    {
        var old = OldDrivers.Pick(OldDrivers.Read());
        return new CleanupItem(c, old.Sum(d => d.Bytes), old.Count);
    }

    // ---------------------------------------------------------------- Lixeira (API do Windows)
    [StructLayout(LayoutKind.Sequential)]
    private struct ShQueryRbInfo
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? rootPath, ref ShQueryRbInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? rootPath, uint flags);

    private static CleanupItem RecycleBinSize(CleanupCategory c)
    {
        var info = new ShQueryRbInfo { cbSize = Marshal.SizeOf<ShQueryRbInfo>() };
        return SHQueryRecycleBinW(null, ref info) == 0
            ? new CleanupItem(c, info.i64Size, (int)Math.Min(int.MaxValue, info.i64NumItems))
            : new CleanupItem(c, 0, 0);
    }
}

/// <summary>Um pacote de driver de terceiros guardado pelo Windows (oemNN.inf).</summary>
public sealed record DriverPackage(string PublishedName, string OriginalName, string Provider, string Class, Version Version, string Folder, long Bytes);

/// <summary>Versões antigas de drivers que o Windows guarda: de cada driver (mesmo arquivo .inf, fabricante e tipo), fica a versão mais nova.</summary>
public static class OldDrivers
{
    /// <summary>Lê os pacotes pelo PowerShell (Get-WindowsDriver em CSV: os nomes das colunas não mudam com o idioma do Windows).</summary>
    public static IReadOnlyList<DriverPackage> Read()
    {
        var (code, output, _) = Shell.Run("powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
            "Get-WindowsDriver -Online | Select-Object Driver,OriginalFileName,ProviderName,ClassName,Version | ConvertTo-Csv -NoTypeInformation");
        if (code != 0) return Array.Empty<DriverPackage>();
        return Parse(output, folder => SpecialCleanups.FolderSize(folder).Bytes);
    }

    public static IReadOnlyList<DriverPackage> Parse(string csv, Func<string, long> folderBytes)
    {
        var lines = csv.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        if (lines.Count < 2) return Array.Empty<DriverPackage>();
        var head = SplitCsv(lines[0]);
        int Col(string name) => head.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        int iDriver = Col("Driver"), iOriginal = Col("OriginalFileName"), iProvider = Col("ProviderName"), iClass = Col("ClassName"), iVersion = Col("Version");
        if (iDriver < 0 || iOriginal < 0 || iVersion < 0) return Array.Empty<DriverPackage>();
        var list = new List<DriverPackage>();
        foreach (string line in lines.Skip(1))
        {
            var f = SplitCsv(line);
            string Get(int i) => i >= 0 && i < f.Count ? f[i] : "";
            string published = Get(iDriver), original = Get(iOriginal);
            if (!published.StartsWith("oem", StringComparison.OrdinalIgnoreCase) || original.Length == 0) continue;
            if (!Version.TryParse(Get(iVersion), out var version)) version = new Version(0, 0);
            int cut = original.LastIndexOfAny(new[] { '\\', '/' });
            string folder = cut > 0 ? original[..cut] : "";
            string file = cut >= 0 ? original[(cut + 1)..] : original;
            list.Add(new DriverPackage(published, file, Get(iProvider), Get(iClass), version, folder, folder.Length > 0 ? folderBytes(folder) : 0));
        }
        return list;
    }

    /// <summary>Os pacotes que sobram: todas as versões menos a mais nova de cada driver.</summary>
    public static IReadOnlyList<DriverPackage> Pick(IEnumerable<DriverPackage> packages) =>
        packages
            .GroupBy(p => (p.OriginalName.ToLowerInvariant(), p.Provider.ToLowerInvariant(), p.Class.ToLowerInvariant()))
            .SelectMany(g => g.OrderByDescending(p => p.Version).ThenByDescending(p => Number(p.PublishedName)).Skip(1))
            .OrderBy(p => p.OriginalName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static int Number(string published) =>
        int.TryParse(new string(published.Where(char.IsDigit).ToArray()), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;

    /// <summary>Divide uma linha de CSV com aspas ("a","b ""c""").</summary>
    public static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        fields.Add(sb.ToString());
        return fields;
    }
}

/// <summary>Botões "Marcar" da tela Limpeza.</summary>
public enum CleanupMark { Recommended, Safe, SafeAndModerate, AdvancedOnly, All, None }

public static class CleanupSelection
{
    public static IReadOnlyList<(CleanupMark Mark, string Title)> Marks { get; } = new[]
    {
        (CleanupMark.Recommended, "Recomendados"),
        (CleanupMark.Safe, "Seguros"),
        (CleanupMark.SafeAndModerate, "Seguros + Moderados"),
        (CleanupMark.AdvancedOnly, "Só avançados"),
        (CleanupMark.All, "Todos"),
        (CleanupMark.None, "Nenhum"),
    };

    /// <summary>O item fica marcado com este botão? Só marca o que tem algo para limpar.</summary>
    public static bool Marked(CleanupItem item, CleanupMark mark) => item.HasSomething && mark switch
    {
        CleanupMark.Recommended => item.Category.DefaultSelected,
        CleanupMark.Safe => item.Category.Level == CleanupLevel.Safe,
        CleanupMark.SafeAndModerate => item.Category.Level != CleanupLevel.Advanced,
        CleanupMark.AdvancedOnly => item.Category.Level == CleanupLevel.Advanced,
        CleanupMark.All => true,
        _ => false,
    };
}
