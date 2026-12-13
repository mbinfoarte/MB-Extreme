namespace MBExtreme.Core.Cleanup;

/// <summary>Pastas que o Windows e os navegadores recriam sozinhos. Nunca inclui cookies, senhas, histórico ou documentos.</summary>
public static class CleanupCatalog
{
    public static IReadOnlyList<CleanupCategory> Create()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string userTemp = Path.GetTempPath();
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var day = TimeSpan.FromDays(1);

        return new[]
        {
            new CleanupCategory("temp-user", "Arquivos temporários do usuário",
                "Sobras de instaladores e programas na pasta Temp.",
                new[] { userTemp }, day,
                Note: "Só arquivos com mais de 1 dia, para não atrapalhar o que está em uso.",
                Group: CleanupGroups.Temp),

            new CleanupCategory("temp-windows", "Arquivos temporários do Windows",
                "Pasta Temp do sistema.",
                new[] { Path.Combine(windows, "Temp") }, day,
                Note: "Só arquivos com mais de 1 dia.",
                Group: CleanupGroups.Temp),

            new CleanupCategory("prefetch", "Prefetch",
                "Lista de programas abertos recentemente que o Windows usa para abrir mais rápido.",
                new[] { Path.Combine(windows, "Prefetch") },
                DefaultSelected: false,
                Note: "Não recomendado no dia a dia: o Windows usa estes arquivos para abrir os programas mais rápido e recria sozinho. Limpe só se um programa estiver abrindo com erro.",
                Level: CleanupLevel.Moderate),

            new CleanupCategory("crash-dumps", "Relatórios de erro e despejos de memória",
                "Arquivos de diagnóstico de travamentos.",
                new[]
                {
                    Path.Combine(local, "CrashDumps"),
                    Path.Combine(windows, "Minidump"),
                    Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportQueue"),
                    Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportArchive"),
                }),

            new CleanupCategory("browser-chromium", "Cache dos navegadores (Chrome, Edge, Brave, Opera)",
                "Imagens e arquivos temporários de sites. Não apaga cookies, senhas nem histórico.",
                ChromiumCaches(local),
                Note: "Sites podem carregar um pouco mais devagar na primeira visita.",
                Group: CleanupGroups.Browsers),

            new CleanupCategory("browser-firefox", "Cache do Firefox",
                "Arquivos temporários de sites. Não apaga cookies, senhas nem histórico.",
                FirefoxCaches(local),
                Group: CleanupGroups.Browsers),

            new CleanupCategory("thumbnails", "Cache de miniaturas",
                "Miniaturas de imagens e vídeos do Explorador de Arquivos.",
                new[] { Path.Combine(local, "Microsoft", "Windows", "Explorer") },
                Note: "As miniaturas são geradas de novo ao abrir as pastas.",
                FilePattern: "thumbcache_*.db",
                Group: CleanupGroups.Cache),

            new CleanupCategory("shader-cache", "Cache de shaders da placa de vídeo (NVIDIA, AMD e DirectX)",
                "Shaders já compilados dos jogos. Limpar resolve travadas depois de trocar o driver da placa de vídeo.",
                new[]
                {
                    Path.Combine(local, "NVIDIA", "DXCache"),
                    Path.Combine(local, "NVIDIA", "GLCache"),
                    Path.Combine(local, "AMD", "DxCache"),
                    Path.Combine(local, "D3DSCache"),
                },
                DefaultSelected: false,
                Note: "Os jogos recompilam os shaders na próxima abertura; a primeira partida pode ter travadas.",
                Level: CleanupLevel.Moderate, Group: CleanupGroups.Cache),

            new CleanupCategory("discord-cache", "Cache do Discord",
                "Imagens, figurinhas e vídeos que o Discord guardou. Não apaga mensagens, login nem configurações.",
                DiscordCaches(roaming),
                Note: "Feche o Discord antes. As imagens são baixadas de novo quando você abre as conversas.",
                Group: CleanupGroups.Programs),

            new CleanupCategory("steam-cache", "Cache e registros do Steam",
                "Páginas da loja guardadas, registros (logs) e relatórios de erro do Steam. Não apaga jogos nem saves.",
                SteamCaches(local),
                DefaultSelected: false,
                Note: "Feche o Steam antes. A loja e a biblioteca podem demorar um pouco mais na primeira abertura.",
                Group: CleanupGroups.Programs),

            new CleanupCategory("recent-docs", "Lista de documentos recentes",
                "Histórico de arquivos abertos que aparece no Explorador, no Iniciar e nas listas de atalhos da barra de tarefas.",
                new[]
                {
                    Path.Combine(roaming, "Microsoft", "Windows", "Recent"),
                },
                DefaultSelected: false,
                Note: "Apaga só os atalhos da lista; os arquivos continuam onde estão. Itens fixados nas listas de atalhos também saem.",
                Level: CleanupLevel.Moderate),

            new CleanupCategory("windows-update", "Cache de download do Windows Update",
                "Arquivos de atualização já baixados.",
                new[] { Path.Combine(windows, "SoftwareDistribution", "Download") },
                DefaultSelected: false,
                Note: "Se houver uma atualização pendente, o Windows baixa de novo.",
                Level: CleanupLevel.Moderate),

            new CleanupCategory("recycle-bin", "Lixeira",
                "Esvazia a Lixeira de todos os discos.",
                Array.Empty<string>(),
                DefaultSelected: false, Level: CleanupLevel.Moderate, Group: CleanupGroups.Temp, Permanent: true, Special: SpecialCleanup.RecycleBin,
                Note: "Depois disso, o que estava na Lixeira não pode mais ser recuperado."),

            new CleanupCategory("delivery-optimization", "Cache da Otimização de Entrega",
                "Cópias de atualizações que o Windows guarda para enviar a outros PCs da rede.",
                new[] { Path.Combine(windows, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache") },
                Note: "O Windows baixa de novo só se precisar."),

            new CleanupCategory("windows-logs", "Registros (logs) antigos do Windows",
                "Arquivos de registro do Windows (CBS e DISM) com mais de 7 dias. Só servem para um técnico investigar problemas antigos.",
                new[] { Path.Combine(windows, "Logs", "CBS"), Path.Combine(windows, "Logs", "DISM") }, TimeSpan.FromDays(7)),

            new CleanupCategory("component-store", "Restos de atualizações antigas do Windows (WinSxS)",
                "Apaga as versões antigas de arquivos do Windows que as atualizações já trocaram, com a ferramenta do próprio Windows (DISM, sem /ResetBase).",
                Array.Empty<string>(),
                DefaultSelected: false, Level: CleanupLevel.Advanced, Permanent: true, Special: SpecialCleanup.ComponentStore,
                Note: "Demora vários minutos. Algumas atualizações antigas podem não poder mais ser desinstaladas. O tamanho só aparece depois de limpar."),

            new CleanupCategory("setup-temp", "Arquivos temporários de instalação do Windows ($WINDOWS.~BT)",
                "Pastas que o Windows cria ao instalar uma versão nova (atualização grande). Apagadas pela Limpeza de Disco do próprio Windows.",
                Array.Empty<string>(),
                DefaultSelected: false, Level: CleanupLevel.Advanced, Special: SpecialCleanup.OldWindowsSetup,
                Note: "Se uma atualização grande estiver pela metade, ela recomeça do zero."),

            new CleanupCategory("icon-cache", "Cache de ícones",
                "Cópia dos ícones de programas e arquivos. Limpar resolve ícone errado ou em branco.",
                new[] { Path.Combine(local, "Microsoft", "Windows", "Explorer") },
                DefaultSelected: false, Level: CleanupLevel.Moderate, Group: CleanupGroups.Cache, FilePattern: "iconcache_*.db",
                Note: "Os que estão em uso são pulados; o Windows recria o resto depois de reiniciar."),

            new CleanupCategory("font-cache", "Cache de fontes",
                "Lista de letras (fontes) que o Windows guarda para abrir programas mais rápido. Limpar resolve letras estranhas ou faltando.",
                new[] { Path.Combine(windows, "ServiceProfiles", "LocalService", "AppData", "Local", "FontCache") },
                DefaultSelected: false, Level: CleanupLevel.Moderate, Group: CleanupGroups.Cache, Special: SpecialCleanup.FontCache,
                Note: "O programa para o serviço de cache de fontes, limpa e liga de novo."),

            new CleanupCategory("driver-installers", "Sobras de instalação de drivers (AMD, NVIDIA e Intel)",
                "Pastas C:\\AMD, C:\\NVIDIA e C:\\Intel que os instaladores de driver deixam no disco. Os drivers continuam instalados.",
                DriverInstallerFolders(),
                DefaultSelected: false, Level: CleanupLevel.Moderate, Group: CleanupGroups.Drivers,
                Note: "Para reinstalar o mesmo driver, baixe de novo no site do fabricante."),

            new CleanupCategory("old-drivers", "Versões antigas de drivers guardadas pelo Windows",
                "De cada driver, o Windows guarda as versões antigas. Fica só a mais nova; driver em uso nunca sai.",
                Array.Empty<string>(),
                DefaultSelected: false, Level: CleanupLevel.Advanced, Group: CleanupGroups.Drivers, Permanent: true, Special: SpecialCleanup.OldDrivers,
                Note: "Depois disso, não dá mais para voltar ao driver anterior pelo Gerenciador de Dispositivos."),
        };
    }

    /// <summary>Pastas que os instaladores de driver deixam na raiz do disco do sistema.</summary>
    public static IReadOnlyList<string> DriverInstallerFolders()
    {
        string drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\') + "\\";
        return new[] { Path.Combine(drive, "AMD"), Path.Combine(drive, "NVIDIA"), Path.Combine(drive, "Intel") };
    }

    private static IReadOnlyList<string> ChromiumCaches(string local)
    {
        var profiles = new[]
        {
            Path.Combine(local, "Google", "Chrome", "User Data"),
            Path.Combine(local, "Microsoft", "Edge", "User Data"),
            Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data"),
            Path.Combine(local, "Opera Software", "Opera Stable"),
        };

        var roots = new List<string>();
        foreach (var profile in profiles)
        {
            if (!Directory.Exists(profile)) continue;
            roots.Add(Path.Combine(profile, "Default", "Cache"));
            roots.Add(Path.Combine(profile, "Default", "Code Cache"));
            roots.Add(Path.Combine(profile, "Default", "GPUCache"));
            roots.Add(Path.Combine(profile, "Cache"));
        }

        return roots;
    }

    /// <summary>Discord estável, PTB e Canary: só as pastas de cache (Cache, Code Cache e GPUCache).</summary>
    public static IReadOnlyList<string> DiscordCaches(string roaming)
    {
        var roots = new List<string>();
        foreach (string app in new[] { "discord", "discordptb", "discordcanary" })
        {
            string folder = Path.Combine(roaming, app);
            if (!Directory.Exists(folder)) continue;
            roots.Add(Path.Combine(folder, "Cache"));
            roots.Add(Path.Combine(folder, "Code Cache"));
            roots.Add(Path.Combine(folder, "GPUCache"));
        }
        return roots;
    }

    /// <summary>Pasta do Steam (do registro, ou a padrão) e as pastas de cache e registros. Nunca steamapps nem userdata.</summary>
    public static IReadOnlyList<string> SteamCaches(string local, string? steamPath = null)
    {
        steamPath ??= SteamFolder();
        var roots = new List<string> { Path.Combine(local, "Steam", "htmlcache") };
        if (steamPath is not null && Directory.Exists(steamPath))
        {
            roots.Add(Path.Combine(steamPath, "appcache", "httpcache"));
            roots.Add(Path.Combine(steamPath, "logs"));
            roots.Add(Path.Combine(steamPath, "dumps"));
        }
        return roots;
    }

    private static string? SteamFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                if (key?.GetValue("SteamPath") is string path && path.Length > 0) return path.Replace('/', '\\');
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { }
        }
        string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return x86.Length > 0 ? Path.Combine(x86, "Steam") : null;
    }

    private static IReadOnlyList<string> FirefoxCaches(string local)
    {
        string profiles = Path.Combine(local, "Mozilla", "Firefox", "Profiles");
        if (!Directory.Exists(profiles)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateDirectories(profiles).Select(p => Path.Combine(p, "cache2")).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }
}
