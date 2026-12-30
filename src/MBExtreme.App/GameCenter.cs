using System.IO;
using System.Net.Http;
using MBExtreme.Core.Games;
using MBExtreme.Core.Notices;

namespace MBExtreme.UI;

/// <summary>
/// Os jogos deste PC: procura sozinho, põe a capa, prepara cada um para o desempenho máximo e avisa quando aparece um jogo novo.
/// Tudo o que vale para o PC inteiro só liga com o jogo aberto; o que é do jogo (placa, driver, prioridade) se desfaz no botão Desfazer.
/// </summary>
internal sealed class GameCenter
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly SemaphoreSlim CoverGate = new(3);
    private static readonly SemaphoreSlim PrepareGate = new(1);
    private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromHours(1) };
    private Task? _scan;
    private string? _steamPath;
    private GpuMaker _maker;
    private int _tier = 2;
    private bool _hardwareRead;

    public static string CoverFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "covers");
    private static string AutoCoverFolder => Path.Combine(CoverFolder, "auto");

    private static bool Allowed => AppServices.License.IsAllowed("gamelibrary");

    public bool Scanning => _scan is { IsCompleted: false };
    /// <summary>Passo atual da procura (posição em <see cref="GameScanner.Steps"/>) e quantos já achou.</summary>
    public int StepIndex { get; private set; }
    public int StepFound { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>A lista mudou ou um jogo ficou pronto (chamado na thread da tela).</summary>
    public event Action? Changed;
    /// <summary>Um jogo ficou pronto ou foi desfeito.</summary>
    public event Action<string>? GameChanged;
    public event Action? StepChanged;

    /// <summary>Com o programa aberto: procura uma vez no começo e depois de hora em hora (rápido, sem olhar os discos).</summary>
    public void Start()
    {
        _timer.Tick += async (_, _) => await BackgroundAsync();
        _timer.Start();
        _ = Task.Delay(TimeSpan.FromSeconds(45)).ContinueWith(_ => _timer.Dispatcher.BeginInvoke(new Action(async () => await BackgroundAsync())));
    }

    private async Task BackgroundAsync()
    {
        if (!Allowed || AppServices.Boost.ActiveGame is not null) return;   // com um jogo aberto não se procura nada
        var last = AppServices.GameLibrary.ScannedAt;
        // os discos são olhados na primeira vez e depois uma vez por dia
        await ScanAsync(full: last is null || AppServices.Settings.GameDiskScanAt is not { } disk || DateTime.Now - disk > TimeSpan.FromDays(1), notify: last is not null);
    }

    /// <summary>Procura os jogos (uma procura por vez: quem chamar no meio espera a mesma).</summary>
    public Task ScanAsync(bool full, bool notify = false)
    {
        if (Scanning) return _scan!;
        return _scan = RunAsync(full, notify);
    }

    private async Task RunAsync(bool full, bool notify)
    {
        LastError = null;
        StepIndex = StepFound = 0;
        var store = AppServices.GameLibrary;
        IReadOnlyList<InstalledGame> news;
        try
        {
            var dispatcher = _timer.Dispatcher;
            var found = await Task.Run(() => full
                ? GameScanner.Scan(store, true, (i, n) => dispatcher.BeginInvoke(new Action(() => { StepIndex = i; StepFound = n; StepChanged?.Invoke(); })))
                : GameScanner.ScanQuick(store));
            news = await Task.Run(() => store.SaveScan(found, DateTime.Now));
            if (full) { AppServices.Settings.GameDiskScanAt = DateTime.Now; AppServices.Settings.Save(); }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            LastError = ex.Message;
            Changed?.Invoke();
            return;
        }
        Changed?.Invoke();
        if (notify && news.Count > 0) Notify(news);
        _ = PrepareAllAsync();
        _ = CoversAsync(store.Found());
    }

    private static void Notify(IReadOnlyList<InstalledGame> news)
    {
        string names = string.Join(", ", news.Take(3).Select(g => g.Name)) + (news.Count > 3 ? $" e mais {news.Count - 3}" : "");
        AppServices.Notices.Add(new Notice("games-" + CoverSearch.FileKey(string.Join("|", news.Select(g => g.Id)))[..12], NoticeKind.News,
            news.Count == 1 ? "Achei um jogo novo" : $"Achei {news.Count} jogos novos", names + ". Já estou preparando para o desempenho máximo.", DateTime.Now, PageKey: "gamelibrary"));
    }

    // ------------------------------------------------------------ preparo automático

    public static GameTitle? TitleOf(InstalledGame game) => GameTitles.Find(game.Name, game.ExeName);

    /// <summary>Placa de vídeo principal do PC (null até <see cref="ReadHardwareAsync"/> terminar).</summary>
    public MBExtreme.Core.Hardware.GpuSummary? Gpu { get; private set; }

    /// <summary>O que mudar dentro do jogo neste PC (null = sem perfil ou o PC ainda não foi lido).</summary>
    public GameTitlePlan? PlanFor(InstalledGame game) =>
        _hardwareRead && TitleOf(game) is { } title ? GameTitles.Plan(title, _maker, _tier) : null;

    private async Task PrepareAllAsync()
    {
        if (!Allowed) return;
        await PrepareGate.WaitAsync();
        try
        {
            // perfis novos publicados no site entram antes de preparar
            try { await GameTitleSync.RefreshAsync(AppServices.Web, MBExtreme.Core.AppInfo.FirebaseProjectId, MBExtreme.Core.AppInfo.FirestoreDatabaseId); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException or System.Text.Json.JsonException) { }

            var games = AppServices.GameLibrary.Found();
            Watch(games);
            foreach (var game in games)
            {
                if (!GameAutoPlan.Needs(game, AppServices.GameLibrary.Get(game.Id), TitleOf(game))) continue;
                await PrepareCoreAsync(game);
            }
        }
        finally { PrepareGate.Release(); }
    }

    /// <summary>Todos os jogos achados entram na lista do Modo Jogo, que passa a ligar sozinho.</summary>
    private static void Watch(IReadOnlyList<InstalledGame> games)
    {
        var settings = AppServices.Settings;
        bool changed = false;
        foreach (var g in games)
        {
            if (g.ExeName is null || AppServices.GameLibrary.Get(g.Id).NoAuto) continue;
            string process = Path.GetFileNameWithoutExtension(g.ExeName);
            if (!GameAutoPlan.CanWatch(process) || settings.GameProcesses.Contains(process, StringComparer.OrdinalIgnoreCase)) continue;
            settings.GameProcesses.Add(process);
            changed = true;
        }
        if (changed) settings.Save();
        if (settings.GameProcesses.Count > 0 && !settings.BoostAuto) AppServices.Boost.SetAuto(true);
        else if (changed) AppServices.Boost.RefreshGames();
    }

    /// <summary>Prepara um jogo agora (também depois de um Desfazer).</summary>
    public async Task PrepareAsync(InstalledGame game)
    {
        AppServices.GameLibrary.Update(game.Id, s => s.NoAuto = false);
        await PrepareGate.WaitAsync();
        try { Watch(new[] { game }); await PrepareCoreAsync(game); }
        finally { PrepareGate.Release(); }
    }

    private async Task PrepareCoreAsync(InstalledGame game)
    {
        if (game.ExeName is not { } exe) return;
        await ReadHardwareAsync();
        var title = TitleOf(game);
        var store = AppServices.GameLibrary;
        var saved = store.Get(game.Id);
        var profile = saved.ProfileKey is { } key ? GameProfiles.Find(key) : title is not null ? GameProfiles.Find(title.Profile) : GameProfiles.Classify(exe, null, null);
        bool reflex = title?.Reflex ?? DriverCatalog.For(exe)?.HasReflex ?? false;
        // vale para todo jogo: placa forte e, na NVIDIA, sem economia de energia só neste jogo
        var driver = DriverPlan.For(profile, _maker, reflex);
        driver = driver with { GpuPreference = GpuPreferenceMode.HighPerformance, PowerMode = _maker == GpuMaker.Nvidia ? driver.PowerMode ?? 1u : driver.PowerMode };
        var extras = _maker == GpuMaker.Nvidia
            ? DriverCatalog.SettingsFor(exe, false).Concat(title is null ? Array.Empty<DriverSetting>() : GameTitles.Plan(title, _maker, _tier).DriverExtras.Where(x => !x.Advanced)).DistinctBy(x => x.Id).ToList()
            : new List<DriverSetting>();
        var tweaks = GameAutoPlan.Tweaks(profile, AppServices.Tweaks);
        if (_maker != GpuMaker.Nvidia || !AppServices.NvidiaDriver.Available) { driver = driver with { PowerMode = null, PreRenderLimit = null }; extras.Clear(); }

        await Task.Run(() =>
        {
            string? path = GameFiles.FindExePath(game);
            Quiet(() => AppServices.GameDriver.Apply(game.Id, exe, path, driver, extras));
            if (title is not null)
            {
                if (title.Priority && ExeGuesser.IsValidExeName(exe) && !Quiet(() => AppServices.GamePriority.IsApplied(exe)))
                    Quiet(() => { AppServices.GamePriority.Apply(exe); store.Update(game.Id, x => x.HighPriority = true); });
                if (title.Fso && !store.Get(game.Id).FsoDisabled && path is not null)
                    Quiet(() => store.Update(game.Id, x => GameWindowService.SetFullscreenOptimizations(path, true, x)));
                if (!store.Get(game.Id).QosApplied && QosCommands.IsSafeExe(exe))
                    Quiet(() => { AppServices.GameQos.Apply(exe); store.Update(game.Id, x => x.QosApplied = true); });
            }
            store.Update(game.Id, x =>
            {
                x.ExeName = exe;
                x.ProfileKey = profile.Key;
                x.TitleKey = title?.Key;
                x.PlanTweaks = tweaks.ToList();
                x.AutoProfile = true;
                x.OptimizedAt = DateTime.Now;
                x.ProfileOffered = GameAutoPlan.Version(title);
            });
        });
        GameChanged?.Invoke(game.Id);
    }

    /// <summary>Volta tudo o que foi mudado para este jogo e não prepara de novo sozinho. Devolve o que não deu para voltar.</summary>
    public async Task<IReadOnlyList<string>> UndoAsync(InstalledGame game)
    {
        await PrepareGate.WaitAsync();
        try
        {
            var failed = await Task.Run(() =>
            {
                var store = AppServices.GameLibrary;
                var s = store.Get(game.Id);
                string? exe = s.ExeName ?? game.ExeName;
                var errors = new List<string>();
                void Try(string what, Action action)
                {
                    try { action(); }
                    catch (Exception ex) when (IsExpected(ex)) { errors.Add($"{what}: {ex.Message}"); }
                }
                Try("Windows", () => errors.AddRange(AppServices.GameOptimization.Undo(game.Id).Failed));
                Try("Placa de vídeo", () => errors.AddRange(AppServices.GameDriver.Undo(game.Id).Failed));
                if (s.HighPriority && exe is not null) Try("Prioridade", () => { AppServices.GamePriority.Revert(exe); store.Update(game.Id, x => x.HighPriority = false); });
                if (s.QosApplied && QosCommands.IsSafeExe(exe)) Try("Rede", () => { AppServices.GameQos.Remove(exe!); store.Update(game.Id, x => x.QosApplied = false); });
                if (s.FsoDisabled && GameFiles.FindExePath(game) is { } path) Try("Tela cheia", () => store.Update(game.Id, x => GameWindowService.SetFullscreenOptimizations(path, false, x)));
                store.Update(game.Id, x => { x.AutoProfile = false; x.SessionActive = false; x.TitleKey = null; x.OptimizedAt = null; x.NoAuto = true; });
                return errors;
            });
            Unwatch(game);
            GameChanged?.Invoke(game.Id);
            return failed;
        }
        finally { PrepareGate.Release(); }
    }

    private static void Unwatch(InstalledGame game)
    {
        if (game.ExeName is null) return;
        string process = Path.GetFileNameWithoutExtension(game.ExeName);
        if (AppServices.Settings.GameProcesses.RemoveAll(p => p.Equals(process, StringComparison.OrdinalIgnoreCase)) == 0) return;
        AppServices.Settings.Save();
        AppServices.Boost.RefreshGames();
    }

    /// <summary>Resposta da pergunta "É jogo?" (vale para sempre).</summary>
    public async Task AnswerAsync(InstalledGame game, bool isGame)
    {
        if (!isGame && GameAutoPlan.Ready(AppServices.GameLibrary.Get(game.Id))) await UndoAsync(game);
        AppServices.GameLibrary.Answer(game.Id, isGame);
        if (!isGame) AppServices.GameLibrary.RemoveManual(game.LaunchTarget ?? "");
        Changed?.Invoke();
        if (!isGame) { Unwatch(game); return; }
        _ = CoversAsync(new[] { game });
        await PrepareAsync(game);
    }

    /// <summary>Jogo escolhido à mão: entra, ganha capa e fica pronto.</summary>
    public async Task AddAsync(string exePath)
    {
        string name = Path.GetFileNameWithoutExtension(exePath);
        try { if (GameDiscovery.CleanName(System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath).ProductName ?? "") is { Length: > 2 and < 60 } product) name = product; }
        catch (FileNotFoundException) { }
        AppServices.GameLibrary.AddManual(name, exePath);
        if (Scanning) await _scan!;
        await ScanAsync(full: false);
    }

    public async Task ReadHardwareAsync()
    {
        if (_hardwareRead) return;
        try
        {
            var hw = await AppServices.Hardware();
            _tier = GameAdvisor.Tier(hw);
            // notebook com duas placas: vale a RTX, mesmo que a do processador diga ter mais memória
            Gpu = hw.Gpus.OrderByDescending(g => RtxCapability.FromName(g.Name)?.Generation ?? 0).ThenByDescending(g => g.VramBytes).FirstOrDefault();
            string n = Gpu?.Name ?? "";
            bool Has(params string[] words) => words.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase));
            _maker = Has("NVIDIA", "GeForce") ? GpuMaker.Nvidia : Has("AMD", "Radeon") ? GpuMaker.Amd : Has("Intel", "Arc") ? GpuMaker.Intel : GpuMaker.Unknown;
            _hardwareRead = true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or AggregateException or System.Management.ManagementException || IsExpected(ex)) { }
    }

    private static bool IsExpected(Exception ex) =>
        ex is UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException or IOException or ArgumentException or System.ComponentModel.Win32Exception;

    private static void Quiet(Action action) { try { action(); } catch (Exception ex) when (IsExpected(ex)) { } }
    private static bool Quiet(Func<bool> read) { try { return read(); } catch (Exception ex) when (IsExpected(ex)) { return false; } }

    // ------------------------------------------------------------ capas

    /// <summary>Arquivo da capa: a escolhida pela pessoa, a da Steam ou a achada na internet pelo nome do jogo. Null = usar o ícone.</summary>
    public async Task<string?> CoverAsync(InstalledGame game, bool search)
    {
        if (CoverSearch.FindCustom(CoverFolder, game.Id) is { } custom) return custom;
        await CoverGate.WaitAsync();
        try
        {
            if (game.SteamAppId is { } app)
            {
                _steamPath ??= await Task.Run(GameScanner.SteamPath);
                if (await Task.Run(() => GameCovers.FindSteamLocal(_steamPath, app)) is { } local) return local;
                if (await GameCovers.DownloadSteamAsync(Http, app, CoverFolder) is { } downloaded) return downloaded;
            }
            if (CoverSearch.FindCustom(AutoCoverFolder, game.Id) is { } auto) return auto;
            if (!search || AppServices.GameLibrary.Get(game.Id).CoverTriedAt is { } tried && DateTime.Now - tried < TimeSpan.FromDays(7)) return null;
            string? file = await CoverAuto.FetchAsync(Http, game.Name, AutoCoverFolder, game.Id);
            if (file is null) AppServices.GameLibrary.Update(game.Id, s => s.CoverTriedAt = DateTime.Now);
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or TaskCanceledException) { return null; }
        finally { CoverGate.Release(); }
    }

    private async Task CoversAsync(IReadOnlyList<InstalledGame> games)
    {
        foreach (var g in games)
        {
            bool had = CoverSearch.FindCustom(AutoCoverFolder, g.Id) is not null || CoverSearch.FindCustom(CoverFolder, g.Id) is not null || g.SteamAppId is not null;
            if (!had && await CoverAsync(g, search: true) is not null) GameChanged?.Invoke(g.Id);
        }
    }
}
