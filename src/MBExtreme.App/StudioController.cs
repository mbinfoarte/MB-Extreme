using System.ComponentModel;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using MBExtreme.Core.Recording;
using MBExtreme.UI.Overlay;
using MBExtreme.UI.Recording;

namespace MBExtreme.UI;

/// <summary>Configuração escolhida na tela do estúdio.</summary>
internal sealed record StudioConfig(
    CaptureSource Source,
    string? GameName,
    int OutputHeight,
    int Fps,
    EncoderOption Encoder,
    int BitrateMbps,
    bool Record,
    bool Mp4,
    StreamTarget? Stream,
    bool Replay,
    int ReplaySeconds,
    bool Beep,
    AudioConfig? Audio,
    int StreamCapMbps = 0,
    int AudioKbps = 160,
    EncoderQuality Quality = EncoderQuality.Balanced,
    IReadOnlyList<CameraOverlay>? Cameras = null,
    PixOverlay? Pix = null,
    string? PixPayload = null,
    ImageFilter? Filter = null,
    IReadOnlyList<OverlayLayer>? Layers = null,
    string? LayersKey = null,
    VerticalLayout? Vertical = null,
    CaptionConfig? Captions = null,
    VerticalLayout? VerticalCopy = null,
    IReadOnlyList<CaptureSource>? SceneCaptures = null,
    IReadOnlyList<SceneLayout>? Scenes = null,
    int ActiveScene = 0,
    SceneTransition Transition = SceneTransition.Cut,
    bool ProgramView = false,
    StreamTarget? VerticalStream = null,
    VerticalPlatform VerticalPlatform = VerticalPlatform.Instagram,
    EncoderOption? VerticalEncoder = null,
    int VerticalBitrateMbps = 0,
    int VerticalQualityLevel = 0,
    EncoderQuality? VerticalEffort = null,
    int VerticalRecFps = 0,
    int QualityLevel = 0,
    bool PostMp4 = false,
    bool Rehearsal = false,
    bool LiveOverlay = false,
    IReadOnlyList<StreamTarget>? ExtraStreams = null,
    bool TenBit = false,
    string? LinkOutput = null)
{
    /// <summary>Várias cenas montadas juntas: trocar de cena não reinicia a captura.</summary>
    public bool LiveScenes => Scenes is { Count: > 1 } && Vertical is null && VerticalCopy is null;
}

/// <summary>Legendas automáticas ao vivo: de onde vem a voz e como a legenda aparece.</summary>
internal sealed record CaptionConfig(bool Microphone, int Size, CaptionPosition Position, CaptionColor Color, bool Uppercase);

/// <summary>Mantém a sessão do estúdio viva enquanto você troca de página e cuida dos atalhos globais (salvar replay, gravar e transmitir).</summary>
internal sealed class StudioController
{
    private const string ReplayFolder = "replay-buffer";

    private readonly Dictionary<StudioAction, int> _hotkeyIds = new();
    private readonly DispatcherTimer _highlightTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private HighlightDetector? _detector;
    private int _detectorSensitivity = -1;
    private bool _autoSaving;
    private bool _saving, _toggling;
    private string? _ffmpeg;
    private CaptionService? _captions;
    private AudioInput? _captionInput;
    private Action<byte[], int>? _captionFeed;

    public StudioController()
    {
        Session.Ended += (_, _) =>
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (WillRecover)
                {
                    _ = RecoverEncoderAsync();
                    return;
                }
                if (Session.EndedUnexpectedly)
                {
                    string? last = Session.LastMessage;
                    Stop();
                    Raise("O estúdio terminou sozinho" + (last is null ? "." : ": " + last), false);
                }
            }));
        _highlightTimer.Tick += (_, _) => HighlightTick();
        Session.EncoderOverloaded += (_, _) => Application.Current?.Dispatcher.BeginInvoke(new Action(async () => await RelieveEncoderAsync()));
    }

    private bool _relieving, _recovering;
    private readonly HashSet<string> _failedEncoders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A sessão caiu por causa do codificador e ainda há outro que passou no teste: o estúdio vai voltar sozinho com ele
    /// (a tela não deve encerrar a live).
    /// </summary>
    public bool WillRecover => _recovering || (Session.EndedUnexpectedly && NextEncoder() is not null);

    private EncoderOption? NextEncoder()
    {
        if (Config is not { } c || _ffmpeg is null) return null;
        if (!EncoderFallback.LooksLikeEncoderCrash(Session.RecentLines, c.Encoder)) return null;
        return EncoderFallback.Next(c.Encoder, AppServices.CachedEncoders ?? Array.Empty<EncoderOption>(), _failedEncoders);
    }

    /// <summary>O codificador travou no meio: volta com o próximo que funciona, sem derrubar a live por mais que alguns segundos.</summary>
    private async Task RecoverEncoderAsync()
    {
        if (_recovering || Config is not { } c || NextEncoder() is not { } next) return;
        _recovering = true;
        try
        {
            _failedEncoders.Add(c.Encoder.FfmpegName);
            Raise(EncoderFallback.Notice(c.Encoder, next), true);
            await RestartAsync(c with { Encoder = next }, keepFailures: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            Stop();
            Raise("O codificador travou e o reserva também não abriu: " + ex.Message, false);
        }
        finally { _recovering = false; }
    }

    /// <summary>
    /// O codificador não deu conta por 10 s: baixa um degrau do esforço (Qualidade → Equilibrado → Rápido) e reinicia. A live volta em
    /// alguns segundos, sem perder quadros depois. No mais leve, só avisa.
    /// </summary>
    private async Task RelieveEncoderAsync()
    {
        if (_relieving || Config is not { } c || !Session.IsRunning) return;
        if (EncoderLoad.StepDown(c.Quality) is not { } lower)
        {
            Raise("O codificador da placa não está dando conta nem no esforço mais leve. Baixe a resolução ou os quadros por segundo.", false);
            return;
        }
        _relieving = true;
        try
        {
            string name = lower == EncoderQuality.Fast ? "Rápido" : "Equilibrado";
            Raise($"O codificador da placa não estava dando conta (quadros perdidos). Baixei o esforço para {name}: a imagem continua fluida.", true);
            await RestartAsync(c with { Quality = lower });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            Raise("Não foi possível aliviar o codificador: " + ex.Message, false);
        }
        finally { _relieving = false; }
    }

    public StudioSession Session { get; } = new();

    public StudioConfig? Config { get; private set; }

    public bool IsRunning => Session.IsRunning;

    /// <summary>Última configuração iniciada pela tela; os atalhos de gravar e transmitir reaproveitam a origem, o codificador e a chave dela.</summary>
    public StudioConfig? LastConfig { get; private set; }

    public bool HotkeyActive => _hotkeyIds.ContainsKey(StudioAction.SaveReplay);

    /// <summary>Atalhos que o Windows não deixou registrar (outro programa já usa).</summary>
    public IReadOnlyList<string> HotkeyFailures { get; private set; } = Array.Empty<string>();

    public static string Folder => ScreenRecorder.Folder;

    public static string ClipsFolder => ReplayBuffer.ClipsFolder(Folder);

    /// <summary>Aviso para a tela (mensagem, deu certo).</summary>
    public event Action<string, bool>? Notice;

    public Task StartAsync(string ffmpeg, StudioConfig config) => StartAsync(ffmpeg, config, keepFailures: false);

    private async Task StartAsync(string ffmpeg, StudioConfig config, bool keepFailures)
    {
        if (!keepFailures) _failedEncoders.Clear();   // começou de novo pela tela: todos os codificadores valem outra vez
        var vertical = config.Vertical;
        var (width, height) = vertical is null
            ? StudioCommand.FitOutput(config.Source.Area.Width, config.Source.Area.Height, config.OutputHeight)
            : (vertical.Width, vertical.Height);
        int fps = config.Fps;
        int bitrate = config.BitrateMbps > 0 ? config.BitrateMbps : FfmpegCommand.DefaultBitrateMbps(width, height, fps);
        int videoKbps = 0, audioKbps = config.AudioKbps, streamMax = StudioCommand.MaxStreamMbps;
        if (config.Stream is { } target)
        {
            // a transmissão segue o padrão da plataforma: resolução, quadros e taxa máximos, e o limite de banda escolhido
            // (no vertical, o "tamanho" da plataforma vale para o lado menor, a largura)
            // várias plataformas: vale o limite da mais restrita (ex.: Twitch 6 Mbps junto com o YouTube)
            var services = (config.ExtraStreams ?? Array.Empty<StreamTarget>()).Select(e => e.Service).Prepend(target.Service).Distinct();
            var plan = services.Select(service => StreamPlan.Build(service, vertical is null ? height : width, fps, config.BitrateMbps, config.StreamCapMbps, config.AudioKbps))
                               .MinBy(p => p.VideoKbps)!;
            if (vertical is null)
            {
                if (plan.Height < height) (width, height) = StudioCommand.FitOutput(config.Source.Area.Width, config.Source.Area.Height, plan.Height);
            }
            else if (plan.Height < width)
            {
                vertical = vertical.ScaledToWidth(plan.Height);
                (width, height) = (vertical.Width, vertical.Height);
            }
            fps = plan.Fps;
            videoKbps = plan.VideoKbps;
            audioKbps = plan.AudioKbps;
            streamMax = (int)Math.Ceiling(plan.VideoKbps / 1000.0);
        }

        DisposeCaptions();
        CaptionOverlay? captionOverlay = null;
        if (config.Captions is { } captionConfig)
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "captions");
            Directory.CreateDirectory(folder);
            captionOverlay = new CaptionOverlay(Path.Combine(folder, "legenda1.txt"), Path.Combine(folder, "legenda2.txt"), CaptionFontFile(), captionConfig.Size,
                captionConfig.Position, captionConfig.Color, captionConfig.Uppercase);
            _captions = new CaptionService(captionOverlay, width);   // cria os arquivos antes do FFmpeg abrir
        }

        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");

        var request = new StudioRequest
        {
            Source = config.Source,
            OutputWidth = width,
            OutputHeight = height,
            Fps = fps,
            Encoder = config.Encoder,
            BitrateMbps = bitrate,
            VideoKbps = videoKbps,
            StreamMaxMbps = streamMax,
            AudioKbps = audioKbps,
            Quality = config.Quality,
            TenBit = config.TenBit,
            LinkOutput = config.LinkOutput,
            Cameras = config.Cameras ?? Array.Empty<CameraOverlay>(),
            Pix = config.Pix,
            Filter = config.Filter,
            Layers = config.Layers ?? Array.Empty<OverlayLayer>(),
            Vertical = vertical,
            Captions = captionOverlay,
            VerticalCopy = config.VerticalCopy is { } copy && (config.Record || config.VerticalStream is not null)
                ? (config.VerticalStream is null ? copy : VerticalLive.Fit(copy, config.VerticalPlatform))
                : null,
            VerticalStream = config.VerticalCopy is null ? null : config.VerticalStream,
            VerticalStreamKbps = VerticalLive.For(config.VerticalPlatform).VideoKbps,
            VerticalFps = config.VerticalStream is null ? config.VerticalRecFps : Math.Min(fps, VerticalLive.For(config.VerticalPlatform).Fps),
            VerticalEncoder = config.VerticalEncoder,
            VerticalBitrateMbps = config.VerticalBitrateMbps,
            VerticalQualityLevel = config.VerticalQualityLevel,
            VerticalEffort = config.VerticalEffort,
            QualityLevel = config.Stream is null ? config.QualityLevel : 0,
            VerticalFile = config.Record && config.VerticalCopy is not null ? "gravacao-" + stamp + "-vertical" + FfmpegCommand.ExtensionFor(config.Mp4) : null,
            WorkingDirectory = Folder,
            RecordFile = config.Record ? "gravacao-" + stamp + FfmpegCommand.ExtensionFor(config.Mp4) : null,
            RecordMp4 = config.Mp4,
            Stream = config.Stream,
            ExtraStreams = config.Stream is null ? Array.Empty<StreamTarget>() : config.ExtraStreams ?? Array.Empty<StreamTarget>(),
            ReplayFolder = config.Replay ? ReplayFolder : null,
            ReplaySeconds = config.ReplaySeconds,
            SceneCaptures = config.SceneCaptures ?? Array.Empty<CaptureSource>(),
            Scenes = config.Scenes ?? Array.Empty<SceneLayout>(),
            ActiveScene = config.ActiveScene,
            Transition = config.Transition,
            ProgramView = true,   // a prévia no ar vem desta imagem (uma captura só); a opção "No ar" só mostra ou esconde o quadro pequeno
            Rehearsal = config.Rehearsal,
            CameraPreviews = true,
        };

        // camada desenhada pelo programa (logo): muda tamanho e posição na hora, sem reiniciar
        DisposeOverlay();
        if (config.LiveOverlay)
        {
            _overlay = new LiveOverlayCanvas(width, height);
            if (OverlayPainter?.Invoke(width, height) is { } firstFrame && firstFrame.Length == width * height * 4) _overlay.Update(firstFrame);
            request = request with { LiveOverlay = _overlay.Input };
        }

        // câmeras pelo relé (como o OBS): abertas uma vez, com o melhor modo (tamanho, quadros e formato), e a live recebe a última imagem
        // num ritmo fixo: um atraso da câmera não trava mais o vídeo inteiro. A prévia usa a mesma câmera aberta.
        var chains = request.Cameras.ToDictionary(c => c.DeviceName, c => c.Filter?.ToChain(), StringComparer.OrdinalIgnoreCase);
        var devices = request.Cameras.Select(c => c.DeviceName)
            .Concat((vertical?.Panes ?? Array.Empty<VerticalPane>()).Concat(request.VerticalCopy?.Panes ?? Array.Empty<VerticalPane>())
                .Where(p => p.Kind == PaneKind.Camera && p.Source is not null).Select(p => p.Source!))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // a qualidade escolhida na aba Câmeras (máxima = nativa, até 4K); o vídeo vertical pede pelo menos Full HD (a câmera ocupa a largura toda)
        int cameraHeight = vertical is not null || request.VerticalCopy is not null ? Math.Max(1080, CameraSource.PreferredHeight) : CameraSource.PreferredHeight;
        AppServices.Cameras.ReleaseAll(this);
        await Task.Run(async () =>
        {
            foreach (string device in devices)
            {
                if (!CameraSource.IsStream(device)) FfmpegRecorder.EnsureCameraMode(ffmpeg, device, cameraHeight);
                try { AppServices.Cameras.Acquire(ffmpeg, device, chains.GetValueOrDefault(device), this); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }   // abre direto no FFmpeg
            }
            // espera a primeira imagem de cada câmera (até 4 s): abrir uma câmera leva um instante
            for (int i = 0; i < 40 && devices.Any(d => AppServices.Cameras.Find(d) is { IsRunning: true, HasFrames: false }); i++) await Task.Delay(100);
        });
        Session.RelayFor = AppServices.Cameras.Find;

        try
        {
            await Session.StartAsync(ffmpeg, request, config.Audio);
        }
        catch
        {
            DisposeCaptions();
            DisposeOverlay();
            AppServices.Cameras.ReleaseAll(this);
            throw;
        }

        if (config.Captions is { } cc) AttachCaptions(cc);
        _ffmpeg = ffmpeg;
        Config = config;
        LastConfig = config;
        _detector = null;
        _highlightTimer.Start();
    }

    /// <summary>Aplica uma configuração nova à sessão que está rodando: para a captura e começa de novo. A transmissão reconecta (alguns segundos fora do ar), a gravação continua num arquivo novo e o replay recomeça vazio.</summary>
    public Task RestartAsync(StudioConfig next) => RestartAsync(next, keepFailures: false);

    private async Task RestartAsync(StudioConfig next, bool keepFailures)
    {
        if (_ffmpeg is null) throw new InvalidOperationException("O estúdio não está ligado.");
        string ffmpeg = _ffmpeg;
        await Task.Run(Stop);
        await StartAsync(ffmpeg, next, keepFailures);
    }

    /// <summary>Troca a cena no ar sem reiniciar (só quando as cenas estão montadas juntas). Devolve false se não deu.</summary>
    public async Task<bool> SwitchSceneAsync(int scene, SceneTransition wanted)
    {
        if (Config is not { LiveScenes: true } config) return false;
        bool ok = await Session.SwitchSceneAsync(scene, wanted);
        if (ok) Config = config with { ActiveScene = scene, Source = config.SceneCaptures![config.Scenes![scene].Capture] };
        return ok;
    }

    private static string Describe(CaptureSource s) => $"{s.Kind}:{s.DisplayIndex}:{s.Area.X},{s.Area.Y},{s.Area.Width},{s.Area.Height}:{s.WindowTitle}";

    /// <summary>Texto que muda sempre que algo que exige reiniciar a captura muda. A chave de transmissão entra só como resumo (nunca em texto).
    /// Com as cenas montadas juntas, a cena no ar não entra: trocar de cena não reinicia.</summary>
    public static string Signature(StudioConfig c)
    {
        var parts = new List<string>
        {
            c.LiveScenes ? "cenas:" + string.Join(";", c.SceneCaptures!.Select(Describe)) : Describe(c.Source),
            c.OutputHeight.ToString(), c.Fps.ToString(), c.Encoder.FfmpegName, c.BitrateMbps.ToString(), c.Record.ToString(), c.Mp4.ToString(),
            c.Replay.ToString(), c.ReplaySeconds.ToString(), c.StreamCapMbps.ToString(), c.AudioKbps.ToString(), c.Quality.ToString(),
            c.Audio is null ? "sem-audio" : $"{c.Audio.CaptureSystem}:{c.Audio.OutputId}:{c.Audio.CaptureMicrophone}:{c.Audio.MicrophoneId}",
        };
        if (c.Stream is { } t)
        {
            byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t.FullUrl));
            parts.Add($"stream:{t.Service}:{Convert.ToHexString(hash, 0, 6)}");
        }
        foreach (var cam in c.Cameras ?? Array.Empty<CameraOverlay>()) parts.Add($"cam:{cam.DeviceName}:{cam.Corner}:{cam.WidthPercent}:{cam.Frame}:{cam.Filter?.ToChain()}");
        parts.Add("filtro:" + c.Filter?.ToChain());
        if (c.Vertical is { } v)
            parts.Add($"vertical:{v.Width}x{v.Height}:{v.Split}:{v.TopPercent}:{v.Divider}:" + string.Join(",", v.Panes.Select(p => $"{p.Kind}/{p.Fit}/{p.Fx}/{p.Fy}/{p.Zoom}/{p.Source}")));
        if (c.VerticalCopy is { } vc) parts.Add($"copia-vertical:{vc.Width}x{vc.Height}:{vc.Split}:{vc.TopPercent}:{vc.Divider}:" + string.Join(",", vc.Panes.Select(p => $"{p.Kind}/{p.Fit}/{p.Fx}/{p.Fy}/{p.Zoom}/{p.Source}")));
        if (c.Captions is { } cap) parts.Add($"legenda:{cap.Microphone}:{cap.Size}:{cap.Position}:{cap.Color}:{cap.Uppercase}");
        foreach (var layer in c.Layers ?? Array.Empty<OverlayLayer>()) parts.Add($"camada:{layer.Kind}:{layer.Corner}:{layer.WidthPercent}:{layer.StartSeconds}:{layer.EveryMinutes}:{layer.ShowSeconds}");
        parts.Add("identidade:" + c.LayersKey);
        if (c.LiveScenes)
        {
            parts.Add($"troca:{c.Transition}");
            foreach (var scene in c.Scenes!) parts.Add($"cena:{scene.Capture}:{string.Join(",", scene.Cameras)}:{scene.Pix}:{string.Join(",", scene.Layers)}");
        }
        parts.Add("no-ar:" + c.ProgramView);
        parts.Add("camada-programa:" + c.LiveOverlay);
        if (c.VerticalStream is { } vt)
        {
            byte[] vhash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(vt.FullUrl));
            parts.Add($"live-vertical:{c.VerticalPlatform}:{Convert.ToHexString(vhash, 0, 6)}");
        }
        if (c.Pix is { } pix)
        {
            byte[] pixHash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(c.PixPayload ?? ""));
            parts.Add($"pix:{pix.Corner}:{pix.WidthPercent}:{pix.EveryMinutes}:{pix.ShowSeconds}:{Convert.ToHexString(pixHash, 0, 6)}");
        }
        return string.Join("|", parts);
    }

    // ---------------------------------------------------------------- clipes automáticos de lances

    private void HighlightTick()
    {
        if (!Session.IsRunning || Config is not { Replay: true })
        {
            _highlightTimer.Stop();
            return;
        }

        var settings = AppServices.Settings;
        if (!settings.StudioAutoClip || !Session.HasAudio || !Session.HasSystemAudio) return;
        int sensitivity = Math.Clamp(settings.StudioAutoClipSensitivity, 0, 2);
        if (_detector is null || sensitivity != _detectorSensitivity)
        {
            _detector = new HighlightDetector((HighlightDetector.Sensitivity)sensitivity);
            _detectorSensitivity = sensitivity;
        }

        // só o som do jogo conta: a sua própria voz no microfone não pode disparar o clipe
        if (_detector.Feed(Session.TakeSystemPeak(), _clock.Elapsed.TotalSeconds) && !_autoSaving)
            _ = SaveHighlightAsync(Math.Clamp(settings.StudioAutoClipAfterSeconds, 0, 20));
    }

    private async Task SaveHighlightAsync(int afterSeconds)
    {
        _autoSaving = true;
        try
        {
            if (AppServices.Settings.StudioClipToast) ClipToast.Show("Lance detectado", $"Salvando o clipe em {afterSeconds} s...");
            if (afterSeconds > 0) await Task.Delay(TimeSpan.FromSeconds(afterSeconds));
            await SaveReplayAsync(automatic: true);
        }
        finally
        {
            _autoSaving = false;
        }
    }

    // ---------------------------------------------------------------- áudio ao vivo

    /// <summary>Muda o volume do som do PC ou do microfone na hora, sem reiniciar a captura.</summary>
    public void SetVolume(bool microphone, float volume) => Session.SetVolume(microphone, volume);

    /// <summary>Muda o tratamento da voz do microfone na hora.</summary>
    public void SetVoice(VoiceEffect effect) => Session.SetVoice(effect);

    /// <summary>Muda limitador, porta de ruído, compressor e filtro na hora.</summary>
    public void SetProcessing(AudioProcessing processing) => Session.SetProcessing(processing);

    public double LimiterReductionDb => Session.LimiterReductionDb;

    public float GetVolume(bool microphone) => Session.GetVolume(microphone);

    // ---------------------------------------------------------------- atalhos globais

    /// <summary>(Re)registra os atalhos das configurações. Chame ao abrir o aplicativo e sempre que a pessoa trocar um atalho.</summary>
    public void ApplyHotkeys(MBExtreme.Core.Settings.AppSettings settings)
    {
        foreach (int id in _hotkeyIds.Values) AppServices.Hotkeys.Unregister(id);
        _hotkeyIds.Clear();

        var wanted = new Dictionary<StudioAction, HotkeyBinding?>
        {
            [StudioAction.SaveReplay] = HotkeyBinding.Parse(settings.StudioHotkeySave),
            [StudioAction.ToggleRecord] = HotkeyBinding.Parse(settings.StudioHotkeyRecord),
            [StudioAction.ToggleStream] = HotkeyBinding.Parse(settings.StudioHotkeyStream),
        };
        var failed = new List<string>();
        var taken = new HashSet<string>();
        foreach (var (action, binding) in wanted)
        {
            if (binding is null) continue;
            if (!taken.Add(binding.Stored)) { failed.Add(binding.Text + " (repetido)"); continue; }
            var captured = action;
            int id = AppServices.Hotkeys.Register(binding, () => OnHotkey(captured));
            if (id == 0) failed.Add(binding.Text + " (em uso por outro programa)");
            else _hotkeyIds[action] = id;
        }

        HotkeyFailures = failed;
    }

    private void OnHotkey(StudioAction action)
    {
        switch (action)
        {
            case StudioAction.SaveReplay:
                if (!Session.IsRunning || Config is not { Replay: true })
                    Raise("Ligue o Replay instantâneo e inicie o estúdio para salvar clipes.", false);
                else
                    _ = SaveReplayAsync();
                break;
            default:
                _ = ToggleAsync(action);
                break;
        }
    }

    /// <summary>Atalho de gravar ou transmitir: se o estúdio está ligado, para; se não, liga só aquela saída com a última configuração usada.</summary>
    private async Task ToggleAsync(StudioAction action)
    {
        if (_toggling) return;
        _toggling = true;
        try
        {
            if (Session.IsRunning || AppServices.Recorder.IsRecording)
            {
                string? file = await Task.Run(Stop);
                Raise(file is null ? "Estúdio parado." : "Gravação salva em " + file, true);
                return;
            }

            if (LastConfig is not { } last || _ffmpeg is null)
            {
                Raise("Abra Gravação e transmissão e inicie uma vez pela tela: o atalho reaproveita a origem e as configurações escolhidas ali.", false);
                return;
            }

            StudioConfig next;
            if (action == StudioAction.ToggleRecord)
            {
                next = last with { Record = true, Stream = null, VerticalStream = null };
            }
            else
            {
                if (last.Stream is null) { Raise("Para transmitir pelo atalho, inicie uma transmissão uma vez pela tela (com a chave) para o programa guardar o destino.", false); return; }
                next = last with { Record = false };
            }

            await StartAsync(_ffmpeg, next);
            Raise(action == StudioAction.ToggleRecord ? "Gravando." : "Transmitindo para " + next.Stream!.DisplayName + ".", true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            Raise("Não foi possível iniciar: " + StudioCommand.MaskSecrets(ex.Message, (LastConfig?.ExtraStreams ?? Array.Empty<StreamTarget>()).Cast<StreamTarget?>().Append(LastConfig?.Stream).ToArray()), false);
        }
        finally
        {
            _toggling = false;
        }
    }

    /// <summary>Para tudo. Devolve o arquivo gravado, se havia.</summary>
    /// <summary>Fonte das legendas: negrito e grosso lê melhor em tela de celular.</summary>
    private static string CaptionFontFile()
    {
        string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        foreach (string name in new[] { "impact.ttf", "arialbd.ttf", "arial.ttf", "segoeuib.ttf" })
        {
            string path = Path.Combine(fonts, name);
            if (File.Exists(path)) return path;
        }
        return Path.Combine(fonts, "arial.ttf");
    }

    private void AttachCaptions(CaptionConfig config)
    {
        if (_captions is not { } service) return;
        var input = Session.CaptionInput(config.Microphone);
        if (input is null)
        {
            Raise(config.Microphone ? "Legendas: ligue o microfone na aba Áudio para ouvir você." : "Legendas: ligue o som do PC na aba Áudio.", false);
            return;
        }

        try
        {
            var engine = new VoskSpeech(SpeechModels.ModelPath(SpeechInstaller.Root));
            var f = input.SourceFormat;
            service.Attach(engine, new WaveFormatInfo(f.SampleRate, f.Channels, f.BitsPerSample, f.Encoding == NAudio.Wave.WaveFormatEncoding.IeeeFloat));
            _captionInput = input;
            _captionFeed = service.Feed;
            input.Captured += _captionFeed;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // falta de biblioteca nativa, modelo faltando ou corrompido: o vídeo segue sem legenda
            Raise("As legendas ao vivo não puderam começar: " + ex.Message, false);
        }
    }

    private void DisposeCaptions()
    {
        if (_captionInput is not null && _captionFeed is not null) _captionInput.Captured -= _captionFeed;
        _captionInput = null;
        _captionFeed = null;
        _captions?.Dispose();
        _captions = null;
    }

    /// <summary>Última legenda mostrada no vídeo (para a pré-visualização).</summary>
    public (string Line1, string Line2)? CaptionNow => _captions?.Shown;

    private LiveOverlayCanvas? _overlay;

    /// <summary>Quem desenha a camada do programa (a tela do estúdio): devolve a imagem BGRA do tamanho pedido, ou null.</summary>
    public Func<int, int, byte[]?>? OverlayPainter { get; set; }

    /// <summary>Redesenha a camada no ar (logo mudou de lugar ou tamanho): entra no vídeo na próxima volta, sem reiniciar.</summary>
    public void RefreshOverlay()
    {
        if (_overlay is not { } canvas || OverlayPainter?.Invoke(canvas.Width, canvas.Height) is not { } frame || frame.Length != canvas.Width * canvas.Height * 4) return;
        canvas.Update(frame);
    }

    private void DisposeOverlay()
    {
        _overlay?.Dispose();
        _overlay = null;
    }

    public string? Stop()
    {
        DisposeCaptions();
        DisposeOverlay();
        var request = Session.Request;
        var config = Config;
        string? file = Session.Stop();   // o relógio dos lances se desliga sozinho no próximo tique (este método roda fora da interface)
        AppServices.Cameras.ReleaseAll(this);   // a câmera continua aberta se a prévia estiver usando
        if (config is { PostMp4: true } && request is not null && _ffmpeg is { } ffmpeg)
        {
            // vídeos verticais: um MP4 comum com o índice no começo, pronto para postar (cópia sem recodificar)
            var toPost = new List<string>();
            if (request.Vertical is not null && file is not null) toPost.Add(file);
            if (request.VerticalFile is { } copy) toPost.Add(Path.Combine(request.WorkingDirectory, copy));
            if (toPost.Count > 0) _ = Task.Run(() => PrepareToPost(ffmpeg, toPost));
        }
        if (Config?.Replay == true) ReplayBuffer.ClearSegments(Path.Combine(Folder, ReplayFolder));
        return file;
    }

    private void PrepareToPost(string ffmpeg, IReadOnlyList<string> files)
    {
        foreach (string input in files)
        {
            if (!File.Exists(input)) continue;
            string output = SocialVideo.PostName(input);
            try
            {
                var info = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                foreach (string a in SocialVideo.PostArgs(input, output)) info.ArgumentList.Add(a);
                using var process = Process.Start(info);
                if (process is null) continue;
                string error = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(600_000)) { process.Kill(true); continue; }
                Raise(process.ExitCode == 0 && File.Exists(output)
                    ? "Vertical pronto para postar: " + Path.GetFileName(output)
                    : "Não foi possível preparar o MP4 para postar: " + error.Trim(), process.ExitCode == 0);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
            {
                Raise("Não foi possível preparar o MP4 para postar: " + ex.Message, false);
            }
        }
    }

    public Task<string?> SaveReplayAsync() => SaveReplayAsync(automatic: false);

    public async Task<string?> SaveReplayAsync(bool automatic)
    {
        if (_saving || !Session.IsRunning || Config is not { Replay: true } config) return null;
        _saving = true;
        try
        {
            string clip = await Session.SaveReplayAsync(ClipsFolder, config.GameName ?? ForegroundGame());
            Raise((automatic ? "Lance salvo automaticamente: " : "Replay salvo: ") + clip, true);
            if (config.Beep) System.Media.SystemSounds.Asterisk.Play();
            if (AppServices.Settings.StudioClipToast) ClipToast.Show(automatic ? "Lance salvo" : "Clipe salvo", Path.GetFileName(clip));
            return clip;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            Raise("Não foi possível salvar o replay: " + ex.Message, false);
            return null;
        }
        finally
        {
            _saving = false;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    /// <summary>Nome do programa em primeiro plano na hora do lance (o jogo), para o nome do clipe e a galeria por jogo.</summary>
    private static string? ForegroundGame()
    {
        try
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            if (pid == 0) return null;
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            string name = process.ProcessName;
            if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase) || name.StartsWith("MBExtreme", StringComparison.OrdinalIgnoreCase)) return null;
            string title = process.MainWindowTitle;
            return title.Length is > 0 and <= 40 ? title : name;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { return null; }
    }

    public void Shutdown()
    {
        if (Session.IsRunning) Stop();
    }

    private void Raise(string message, bool ok) =>
        Application.Current?.Dispatcher.BeginInvoke(new Action(() => Notice?.Invoke(message, ok)));
}
