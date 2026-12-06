using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using MBExtreme.Core.Apps;
using MBExtreme.Core.Network;
using MBExtreme.Core.Progress;
using MBExtreme.Core.Recording;
using MBExtreme.Core.Settings;
using MBExtreme.UI.Controls;
using MBExtreme.UI.Recording;

namespace MBExtreme.UI.Pages;

/// <summary>Estúdio: grava a tela ou uma janela, transmite ao vivo e guarda os melhores momentos (replay), com som do PC e microfone.</summary>
public sealed partial class StudioPage : ToolPageBase
{
    private static readonly (string Name, int Height)[] Resolutions =
        { ("Original", 0), ("1080p", 1080), ("1440p", 1440), ("4K 2160p", 2160), ("720p", 720) };
    private static readonly int[] FpsOptions = { 30, 60 };
    private static readonly int[] BitrateOptions = { 0, 8, 12, 20, 35, 50 };
    private static readonly int[] ReplayOptions = { 30, 60, 120, 300 };
    private static readonly int[] AudioKbpsOptions = { 96, 128, 160, 192, 256, 320 };
    private static readonly int[] CapOptions = { 0, 3, 4, 5, 6, 8, 10, 15, 20 };
    private static readonly string[] CornerNames = { "↖ Superior esquerdo", "↗ Superior direito", "↙ Inferior esquerdo", "↘ Inferior direito" };
    private static readonly (string Name, double Value)[] Volumes = { ("Mudo", 0), ("50%", 0.5), ("100%", 1), ("150%", 1.5) };
    private static readonly int[] AviRates = { 10, 15, 30 };
    private static readonly double[] AviScales = { 1.0, 0.75, 0.5 };

    private readonly AppSettings _s = AppServices.Settings;
    private readonly StudioController _studio = AppServices.Studio;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    private readonly Button _start;
    private readonly Button _stop;
    private readonly Button _saveReplay;
    private readonly StackPanel _config = new();
    private readonly StackPanel _tabVideo = new(), _tabAudio = new(), _tabCamera = new(), _tabStream = new(), _tabReplay = new(), _tabShortcuts = new(), _tabAdvanced = new();
    private readonly Border _tileRecord = new(), _tileStream = new(), _tileReplay = new();
    private readonly Dictionary<Border, (string Kind, List<Shape> Strokes, List<Shape> Fills)> _tileIcons = new();
    private readonly NetThroughput.Sampler _net = new();
    private (double Up, double Down) _rate;
    private readonly TextBlock _netNow = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _planText = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _specText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly TextBlock _hotkeyNote = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _uploadResult = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly TextBlock _liveNet = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _liveButtons = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Grid _previewHost = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly List<Border> _ghosts = new();
    private readonly StackPanel _tabPix = new(), _tabStats = new(), _tabChannel = new(), _tabImage = new();
    private ChatPanel? _chatPanel;
    private readonly TextBox _chName = new() { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 40 };
    private readonly TextBox _chPresenter = new() { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 40 };
    private readonly TextBox _chTagline = new() { Width = 360, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 60 };
    private readonly System.Windows.Controls.Image _introPreview = new() { Height = 70, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
    private readonly System.Windows.Controls.Image _lowerPreview = new() { Height = 44, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
    private readonly System.Windows.Controls.Image _logoPreview = new() { Height = 56, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
    private readonly System.Windows.Controls.Image _pixOwnPreview = new() { Height = 150, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
    private static readonly string OverlayFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "overlays");
    private readonly LiveStatsService _stats = new(new HttpClient { Timeout = TimeSpan.FromSeconds(12) });
    private readonly ViewerHistory _viewers = new(120);
    private readonly LiveChart _viewerChart = new(60, Color.FromRgb(0xFF, 0xC4, 0x00)) { Height = 70, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Border _statsCard = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock _statsViewers = new() { FontSize = 26, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _statsLine = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private readonly TextBlock _statsTitle = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _statsError = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _statsTest = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly PasswordBox _statsKey = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _statsId = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _twitchId = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 64 };
    private readonly PasswordBox _twitchSecret = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    private bool _statsBusy, _hasStats, _syncingId, _wasStreaming;
    private readonly TextBox _pixKey = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _pixName = new() { Width = 220, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 25 };
    private readonly TextBox _pixCity = new() { Width = 160, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 15 };
    private readonly TextBox _pixAmount = new() { Width = 100, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 10 };
    private readonly TextBox _pixNote = new() { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 40 };
    private readonly TextBlock _pixStatus = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly System.Windows.Controls.Image _pixPreview = new() { Width = 170, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
    private string? _pixPayload;
    private readonly Border _pending = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock _pendingText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly Button _pendingButton = new() { Content = "Aplicar agora", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _muteMic = new() { Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(11, 4, 11, 4), FontSize = 12 };
    private readonly Button _muteSystem = new() { Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(11, 4, 11, 4), FontSize = 12 };
    private readonly TextBlock _autoClipState = new() { FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private bool _applying, _restartWarned;
    private int _tickCount, _previewTick;
    private static readonly string PixImagePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "pix-qr.png");
    private readonly StackPanel _displayHost = new();
    private readonly TextBox _chatId = new() { Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
    private IReadOnlyList<string> _cameraList = Array.Empty<string>();
    private bool _keyLoaded, _uploadBusy, _wasRunning;
    private int _displayIndex;
    private int _fitMbps;
    private readonly TextBlock _tileRecordState = new(), _tileStreamState = new(), _tileReplayState = new();
    private readonly System.Windows.Controls.Image _preview = new() { Stretch = Stretch.Uniform, MaxHeight = 220, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _previewNote = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private bool _previewBusy;
    private int _syncTick;
    private readonly TextBlock _health = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _engineStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _qualityEncoder = new();
    private readonly StackPanel _displayPanel = new();
    private readonly StackPanel _windowPanel = new();
    private readonly StackPanel _streamPanel = new();
    private readonly StackPanel _replayPanel = new();
    private readonly StackPanel _recordPanel = new();
    private readonly StackPanel _live = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock _liveText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
    private readonly TextBlock _replayText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _warnings = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _level = new() { Minimum = 0, Maximum = 100, Height = 8, Margin = new Thickness(0, 8, 0, 0) };
    private readonly StackPanel _files = new();
    private readonly PickList _windows;
    private readonly PickList _mics;
    private readonly PickList _outputs;
    private readonly TextBox _customUrl = new() { Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
    private readonly PasswordBox _key = new() { Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
    private readonly CheckBox _remember;

    private IReadOnlyList<EncoderOption> _encoders = Array.Empty<EncoderOption>();
    private IReadOnlyList<DisplayInfo> _displayList = Array.Empty<DisplayInfo>();
    private IReadOnlyList<WindowInfo> _windowList = Array.Empty<WindowInfo>();
    private IReadOnlyList<AudioDevice> _micList = Array.Empty<AudioDevice>();
    private IReadOnlyList<AudioDevice> _outList = Array.Empty<AudioDevice>();
    private string? _ffmpegPath;

    private bool _outRecord = true, _outStream, _outReplay;
    private int _sourceTab;          // 0 = tela, 1 = janela, 2 = placa de captura
    private readonly StackPanel _cardPanel = new();
    private IReadOnlyList<string> _cardList = Array.Empty<string>();

    /// <summary>Placa de captura escolhida (tela principal), ou null.</summary>
    private string? CardName() => _s.StudioCaptureCard.Length > 0 && CameraOverlay.IsValidName(_s.StudioCaptureCard) ? _s.StudioCaptureCard : null;

    private readonly WrapPanel _sourceChips = new();

    private void BuildSourceChips()
    {
        _sourceChips.Children.Clear();
        _sourceChips.Children.Add(Chips(new[] { "Tela inteira", "Janela de um programa", "Placa de captura (console ou outro PC)" }, _sourceTab, SelectSourceTab));
    }

    /// <summary>Escolhe de onde vem a imagem: 0 tela, 1 janela, 2 placa de captura.</summary>
    private void SelectSourceTab(int i)
    {
        _sourceTab = i;
        _displayPanel.Visibility = Vis(i == 0);
        _windowPanel.Visibility = Vis(i == 1);
        _cardPanel.Visibility = Vis(i == 2);
        if (i == 1) RefreshWindows();
        if (i == 2) _ = RefreshCardsAsync();
        UpdatePlan();
        RefreshCaptureButton();
    }

    /// <summary>Abre a janela "De onde vem a imagem" já na opção pedida (usado pelo "+ Adicionar fonte").</summary>
    private void OpenCaptureChooser(int tab)
    {
        if (tab != _sourceTab) { SelectSourceTab(tab); BuildSourceChips(); }
        else if (tab == 2) _ = RefreshCardsAsync();
        ShowEditor("De onde vem a imagem do jogo", _capturePanel, RefreshCaptureButton, 600);
    }

    /// <summary>Lista as placas (dispositivos de vídeo do Windows) e lê a resolução própria da escolhida (até 4K, com o máximo de quadros).</summary>
    private async Task RefreshCardsAsync()
    {
        if (_ffmpegPath is null) { SetStatus("O motor de vídeo ainda está sendo preparado. Tente de novo em alguns segundos.", "WarnBrush"); return; }
        string ffmpeg = _ffmpegPath;
        _cardPanel.Children.Clear();
        _cardPanel.Children.Add(Muted("Procurando placas de captura...", 11.5));
        _cardList = await Task.Run(() => CaptureDevices.Sort(FfmpegRecorder.ListCameras(ffmpeg)).Select(d => d.Name).ToList());   // placas primeiro
        if (CardName() is { } chosen && _cardList.Contains(chosen)) await Task.Run(() => FfmpegRecorder.EnsureCardMode(ffmpeg, chosen));
        BuildCardPanel();
    }

    private void BuildCardPanel()
    {
        _cardPanel.Children.Clear();
        if (_cardList.Count == 0)
        {
            _cardPanel.Children.Add(Muted("Nenhuma placa encontrada. Ligue a placa de captura (USB ou PCIe) e clique em Procurar de novo.", 11.5));
        }
        else
        {
            int selected = Math.Max(0, _cardList.ToList().FindIndex(c => c.Equals(_s.StudioCaptureCard, StringComparison.OrdinalIgnoreCase)));
            if (CardName() is null) { _s.StudioCaptureCard = _cardList[0]; }
            _cardPanel.Children.Add(Chips(_cardList.Select(n => $"{n} ({new VideoDevice(n, CaptureDevices.Classify(n)).KindText})").ToList(), selected, i =>
            {
                _s.StudioCaptureCard = _cardList[i];
                _s.Save();
                _ = RefreshCardsAsync();
                UpdatePlan();
                RefreshCaptureButton();
            }));
            string mode = CardName() is { } c && CameraSource.CardModes.TryGetValue(c, out var m) ? m.CardTitle : "o melhor modo que a placa oferecer";
            _cardPanel.Children.Add(Muted($"Imagem: {mode}.", 11));
            BuildCardAudio();
        }
        var again = SmallButton("Procurar de novo", async (_, _) => await RefreshCardsAsync());
        again.Margin = new Thickness(0, 4, 0, 4);
        again.Padding = new Thickness(10, 3, 10, 3);
        again.FontSize = 12;
        again.HorizontalAlignment = HorizontalAlignment.Left;
        _cardPanel.Children.Add(again);
    }

    /// <summary>
    /// Som da placa: no Windows ela aparece como um "microfone". O MB acha qual é pelo nome da placa e leva esse som para a live
    /// junto com o som do PC e o seu microfone (antes só dava para usar no lugar do microfone).
    /// </summary>
    private void BuildCardAudio() => BuildCardAudio(_cardPanel, CardName());

    private void BuildCardAudio(Panel target, string? card)
    {
        var inputs = AudioDevices.Microphones();
        if (card is not null && (_s.StudioCardAudioId is null || inputs.All(d => d.Id != _s.StudioCardAudioId))
            && CaptureCardAudio.Find(card, inputs) is { } found)
        {
            _s.StudioCardAudioId = found.Id;
            _s.Save();
        }
        target.Children.Add(new TextBlock { Text = "Som do jogo (vem pela placa)", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
        var names = new List<string> { "Sem o som da placa" };
        names.AddRange(inputs.Select(d => d.Name));
        int selected = !_s.StudioCardAudio ? 0 : Math.Max(0, inputs.ToList().FindIndex(d => d.Id == _s.StudioCardAudioId) + 1);
        target.Children.Add(Chips(names, selected, i =>
        {
            _s.StudioCardAudio = i > 0;
            if (i > 0) _s.StudioCardAudioId = inputs[i - 1].Id;
            _s.Save();
        }));
        target.Children.Add(Muted(selected > 0
            ? "Entra na live junto com o som do PC e o seu microfone. Se o nome não for o da sua placa, escolha outro acima."
            : "Não achei o som da placa pelo nome. Escolha acima o dispositivo de som dela (às vezes aparece como \"Digital Audio Interface\").", 11));
    }

    /// <summary>A placa como origem: tamanho pelo modo lido (padrão Full HD).</summary>
    private CaptureSource? CardSource() => CardName() is { } card ? CardSourceFor(card) : null;

    /// <summary>Placa de captura da cena escolhida (fonte da cena em "Placa de captura"), ou null.</summary>
    private string? SceneCardName() =>
        SceneCaptureItem(CurrentScene) is { CaptureMode: 4, Card: { } c } && CameraOverlay.IsValidName(c) ? c : null;

    /// <summary>A placa que a prévia e a live usam agora: a da cena ou, sem ela, a escolha de baixo da prévia.</summary>
    private string? ActiveCard() => SceneCardName() ?? (_sourceTab == 2 && SceneGrabTarget() is null ? CardName() : null);

    private static CaptureSource CardSourceFor(string card)
    {
        var size = CameraSource.CardModes.TryGetValue(card, out var m) ? new PixelRect(0, 0, m.Width, m.Height) : new PixelRect(0, 0, 1920, 1080);
        return new CaptureSource(SourceKind.CaptureCard, 0, size, "Placa de captura: " + card, card);
    }
    private int _windowMode;         // 0 = recorte da tela, 1 = conteúdo da janela (GDI)
    private int _encoderIndex;
    private int _aviRate = 1, _aviScale = 1;
    private int _settingsTab;
    private int _tier = 2;

    public StudioPage() : base("Gravação e transmissão",
        "Grave, transmita ao vivo e salve replays, com cenas, câmeras e áudio. Os vídeos ficam em Vídeos\\MB Extreme.")
    {
        _start = AddButton("Iniciar", async (_, _) => await BeginAsync());
        _stop = AddButton("Parar", async (_, _) => await EndAsync(), false);
        _saveReplay = AddButton("Salvar replay", async (_, _) => await _studio.SaveReplayAsync(), false);
        AddButton("Abrir pasta", (_, _) => OpenFolder(), false);
        HideHeader();   // o topo é desenhado pela página, como na maquete: título, REC e AO VIVO

        _windows = new PickList(this, 130);
        _mics = new PickList(this, 62);
        _outputs = new PickList(this, 62);
        _remember = new CheckBox { Content = "Lembrar a chave neste PC (protegida pelo Windows, só este usuário lê)", Foreground = Brush("TextBrush"), Margin = new Thickness(0, 8, 0, 0) };

        Body.Margin = new Thickness(0);
        Body.Children.Add(BuildTopBar());
        BuildLive();
        BuildStatsCard();
        // o chat abre numa janela própria (pelo cartão Extras ou sozinho quando a live começa)
        _chatPanel = new ChatPanel(() => (CurrentService(), _statsId.Text, _statsKey.Password));
        Body.Children.Add(_config);
        BuildSource();
        BuildTiles();
        BuildSettings();
        BuildEngine();
        BuildVideo();
        MigrateCamera();
        BuildVertical();
        BuildImage();
        BuildChannel();
        BuildAudio();
        RebuildCameras();
        BuildPix();
        BuildStream();
        BuildStatsTab();
        BuildReplaySettings();
        BuildShortcuts();
        BuildCompat();
        BuildSceneOptions();

        Body.Children.Add(BuildFilesHeader());
        Body.Children.Add(_files);

        _studio.Notice += OnNotice;
        _camTimer.Tick += (_, _) => DrawCameraFrames();
        _studio.Session.ProgramFrameArrived += OnProgramFrameArrived;
        Unloaded += (_, _) => _studio.Session.ProgramFrameArrived -= OnProgramFrameArrived;
        Loaded += (_, _) => { _studio.Session.ProgramFrameArrived -= OnProgramFrameArrived; _studio.Session.ProgramFrameArrived += OnProgramFrameArrived; };
        InitLiveOverlay();
        _timer.Tick += (_, _) => Tick();
        _statsTimer.Tick += async (_, _) =>
        {
            if (_s.StudioStatsOn && _studio.IsRunning && _studio.Config?.Stream is not null) await RefreshStatsAsync(false);
        };
        _previewTimer.Tick += async (_, _) =>
        {
            if (++_syncTick % 3 == 0) SyncCameraFeeds();
            RefreshProgramView();
            RefreshCameraFramesFromSession();
            if (_syncTick % 20 == 0) _ = SampleUsageAsync();
            await UpdatePreviewAsync();
        };
        Loaded += async (_, _) =>
        {
            ApplyCameraQuality(reopen: false);
            _timer.Start();
            _statsTimer.Start();
            _previewTimer.Start();
            RefreshFiles();
            RefreshState();
            await InitAsync();
        };
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            _statsTimer.Stop();
            _previewTimer.Stop();
            StopAllFeeds();
            StopScreenFeed();
            _usage?.Dispose();
            _usage = null;
            _studio.Notice -= OnNotice;
        };
    }

    // ---------------------------------------------------------------- construção da tela

    private void BuildLive()
    {
        _live.Children.Add(Heading("Ao vivo"));
        var panel = new StackPanel();
        panel.Children.Add(_liveText);
        panel.Children.Add(_level);
        panel.Children.Add(_health);
        panel.Children.Add(_liveNet);
        panel.Children.Add(_replayText);
        panel.Children.Add(_warnings);
        panel.Children.Add(_liveButtons);
        _live.Children.Add(CardOf(panel));
        _warnings.Foreground = Brush("WarnBrush");
        _replayText.Foreground = Brush("MutedBrush");
        _replayText.Margin = new Thickness(0, 6, 0, 0);
        _warnings.Margin = new Thickness(0, 6, 0, 0);
        _liveNet.Foreground = Brush("MutedBrush");
        _liveNet.FontSize = 12;
        var chat = SmallButton("Abrir o chat", (_, _) => OpenChat(), false);
        chat.Margin = new Thickness(0, 0, 8, 0);
        _liveButtons.Children.Add(chat);

        // áudio ao vivo: vale na hora, sem reiniciar
        var audio = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        _muteMic.Click += (_, _) => ToggleMute(true, _studio.GetVolume(true) > 0.001f);
        _muteSystem.Click += (_, _) => ToggleMute(false, _studio.GetVolume(false) > 0.001f);
        audio.Children.Add(_muteMic);
        audio.Children.Add(_muteSystem);
        panel.Children.Add(audio);
        _autoClipState.Margin = new Thickness(0, 6, 0, 0);

        // mudanças que exigem reiniciar a captura
        _pending.Style = (Style)FindResource("Card");
        _pending.BorderBrush = Brush("WarnBrush");
        _pending.Padding = new Thickness(12, 8, 12, 8);
        _pending.Margin = new Thickness(0, 8, 0, 0);
        _pendingText.Foreground = Brush("WarnBrush");
        _pendingButton.Style = (Style)FindResource("PrimaryButton");
        _pendingButton.Click += async (_, _) => await ApplyAsync();
        var pendingRow = new Grid();
        pendingRow.ColumnDefinitions.Add(new ColumnDefinition());
        pendingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pendingRow.Children.Add(_pendingText);
        Grid.SetColumn(_pendingButton, 1);
        pendingRow.Children.Add(_pendingButton);
        _pending.Child = pendingRow;
        panel.Children.Add(_pending);
    }

    /// <summary>Botões de escolha única, pequenos e que quebram de linha (o estúdio tem muitas opções).</summary>
    private WrapPanel Chips(IReadOnlyList<string> options, int selected, Action<int> onChange)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        var buttons = new List<Button>();
        void Paint(int index)
        {
            for (int i = 0; i < buttons.Count; i++) buttons[i].Style = (Style)FindResource(i == index ? "PrimaryButton" : "GhostButton");
            foreach (var b in buttons) { b.Padding = new Thickness(10, 3, 10, 3); b.FontSize = 12; }
        }

        for (int i = 0; i < options.Count; i++)
        {
            int index = i;
            var button = new Button { Content = options[i], Margin = new Thickness(0, 0, 5, 5) };
            button.Click += (_, _) => { Paint(index); onChange(index); };
            buttons.Add(button);
            panel.Children.Add(button);
        }
        Paint(selected);
        return panel;
    }

    /// <summary>Tira o elemento de onde ele estava (um elemento só pode ter um pai; as abas são remontadas quando uma escolha muda).</summary>
    private static void Detach(FrameworkElement element)
    {
        switch (element.Parent)
        {
            case Panel panel: panel.Children.Remove(element); break;
            case Decorator decorator: decorator.Child = null; break;
            case ContentControl control: control.Content = null; break;
        }
    }

    /// <summary>Uma linha de configuração: o nome à esquerda e as opções ao lado (gasta menos altura que o nome em cima).</summary>
    private static Grid Field(UIElement label, UIElement content, double labelWidth = 150)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        if (label is FrameworkElement fe) fe.Margin = new Thickness(0, 5, 8, 0);
        grid.Children.Add(label);
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        return grid;
    }

    private Grid Field(string label, UIElement content, double labelWidth = 150) => Field(Muted(label, 12), content, labelWidth);

    // ---- três blocos: Replay, Gravar, Transmitir (com ícone)

    private void BuildTiles()
    {
        // coluna de controle, como na maquete: Iniciar, o tempo, as três saídas, o público
        var column = new StackPanel();
        column.Children.Add(BuildBigStart());
        column.Children.Add(_timerText);
        var outputs = _outputsGrid;
        outputs.Children.Clear();
        outputs.Children.Add(MakeTile(_tileRecord, _tileRecordState, "record", "Gravar", "Salva no computador", () => { _outRecord = !_outRecord; }));
        outputs.Children.Add(MakeTile(_tileStream, _tileStreamState, "stream", "Transmitir", "Envia para YouTube / Twitch", () => { _outStream = !_outStream; }));
        outputs.Children.Add(MakeTile(_tileReplay, _tileReplayState, "replay", "Replay", "Guarda os últimos segundos", () => { _outReplay = !_outReplay; }));
        var outputsCard = CardOf(outputs);
        outputsCard.Padding = new Thickness(8);
        outputsCard.CornerRadius = new CornerRadius(12);
        outputsCard.Margin = new Thickness(0, 0, 0, 12);
        column.Children.Add(outputsCard);
        Detach(_saveReplay);
        _saveReplay.Margin = new Thickness(0, 0, 0, 12);
        _saveReplay.HorizontalAlignment = HorizontalAlignment.Stretch;
        column.Children.Add(_saveReplay);
        Detach(_statsCard);
        column.Children.Add(_statsCard);
        _controlsColumn = column;
        _top.Children.Add(column);
        ArrangeTop();
        RefreshTiles();
    }

    /// <summary>Ícones desenhados em vetor (não dependem de fonte): replay = seta de volta com relógio, gravar = círculo de gravação, transmitir = ponto com ondas.</summary>
    private (FrameworkElement Icon, List<Shape> Strokes, List<Shape> Fills) BuildIcon(string kind)
    {
        var strokes = new List<Shape>();
        var fills = new List<Shape>();
        var canvas = new Canvas { Width = 24, Height = 24 };

        void Line(string data)
        {
            var path = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(data), StrokeThickness = 1.8, Fill = Brushes.Transparent,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            };
            strokes.Add(path);
            canvas.Children.Add(path);
        }

        void Dot(string data)
        {
            var path = new System.Windows.Shapes.Path { Data = Geometry.Parse(data) };
            fills.Add(path);
            canvas.Children.Add(path);
        }

        switch (kind)
        {
            case "replay":
                Line("M3.6,12 A8.4,8.4 0 1 0 6.1,6");
                Line("M3.2,3.4 L3.2,8.2 L8,8.2");
                Line("M12,7.6 L12,12 L15.2,13.8");
                break;
            case "gear":
                Line("M12,8.6 A3.4,3.4 0 1 1 11.99,8.6 Z");
                Line("M12,2.5 L12,5.2 M12,18.8 L12,21.5 M2.5,12 L5.2,12 M18.8,12 L21.5,12");
                Line("M5.3,5.3 L7.2,7.2 M16.8,16.8 L18.7,18.7 M5.3,18.7 L7.2,16.8 M16.8,7.2 L18.7,5.3");
                break;
            case "record":
                Line("M12,3 A9,9 0 1 1 11.99,3 Z");
                Dot("M12,7.5 A4.5,4.5 0 1 1 11.99,7.5 Z");
                break;
            default:
                Dot("M12,10 A2,2 0 1 1 11.99,10 Z");
                Line("M8.5,8.5 A5,5 0 0 0 8.5,15.5");
                Line("M15.5,8.5 A5,5 0 0 1 15.5,15.5");
                Line("M5.6,5.6 A9,9 0 0 0 5.6,18.4");
                Line("M18.4,5.6 A9,9 0 0 1 18.4,18.4");
                break;
        }

        return (new Viewbox { Width = 30, Height = 30, Child = canvas, VerticalAlignment = VerticalAlignment.Center }, strokes, fills);
    }

    private readonly Dictionary<Border, (Border Track, System.Windows.Shapes.Ellipse Knob)> _tileSwitches = new();

    /// <summary>Uma linha de saída como na maquete: nome, uma frase e a chave liga/desliga à direita. A linha inteira é clicável.</summary>
    private Border MakeTile(Border tile, TextBlock state, string kind, string title, string hint, Action toggle)
    {
        _ = kind;
        state.Visibility = Visibility.Collapsed;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = hint, FontSize = 11, Foreground = Brush("MutedBrush") });
        var knob = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Margin = new Thickness(3, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
        var track = new Border { Width = 34, Height = 20, CornerRadius = new CornerRadius(10), Child = knob, VerticalAlignment = VerticalAlignment.Center };
        _tileSwitches[tile] = (track, knob);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(text);
        Grid.SetColumn(track, 1);
        row.Children.Add(track);

        tile.Child = row;
        tile.MinHeight = 44;
        tile.Padding = new Thickness(10, 5, 10, 5);
        tile.Margin = new Thickness(0, 0, 0, 4);
        tile.CornerRadius = new CornerRadius(10);
        tile.BorderThickness = new Thickness(1);
        tile.Cursor = System.Windows.Input.Cursors.Hand;
        tile.MouseLeftButtonUp += (_, _) =>
        {
            if (AppServices.Recorder.IsRecording) return;
            toggle();
            RefreshTiles();
            UpdatePlan();
            UpdateAutoClipText();
        };
        return tile;
    }

    private void RefreshTiles()
    {
        void Paint(Border tile, bool on)
        {
            tile.Background = on ? Frozen(Color.FromRgb(0x24, 0x21, 0x0F)) : Brushes.Transparent;
            tile.BorderBrush = on ? Yellow : Brushes.Transparent;
            if (!_tileSwitches.TryGetValue(tile, out var sw)) return;
            sw.Track.Background = on ? Yellow : Frozen(Color.FromRgb(0x3A, 0x3A, 0x40));
            sw.Knob.Fill = on ? Ink : Frozen(Color.FromRgb(0xD8, 0xD8, 0xDC));
            sw.Knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        }

        Paint(_tileRecord, _outRecord);
        Paint(_tileStream, _outStream);
        Paint(_tileReplay, _outReplay);
    }

    // ---- origem com pré-visualização

    private Grid _top = new();

    private void BuildSource()
    {
        // como na maquete: a prévia grande à esquerda e a coluna de controle fixa à direita
        // monitor em pé (janela estreita): a prévia vai para cima, na largura toda, e os controles descem (StudioPage.Arrange.cs)
        _top = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        _top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 320 });
        _top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(_s.StudioControlsWidth, 240, 560)) });
        _top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _preview.MaxHeight = Math.Clamp(_s.StudioPreviewHeight, 200, 1400);
        _previewNote.Foreground = Brush("MutedBrush");
        _previewNote.FontSize = 11;
        _previewHost.Children.Add(_preview);
        _preview.SizeChanged += (_, _) => UpdateGhosts();

        var previewCard = CardOf(BuildPreviewArea());
        previewCard.Padding = new Thickness(14, 12, 14, 10);
        previewCard.CornerRadius = new CornerRadius(12);
        _previewCard = previewCard;
        _top.Children.Add(previewCard);
        AddLayoutGrips();

        // o que capturar fica numa janela pequena (botão na linha de baixo da prévia)
        _capturePanel.Children.Add(new TextBlock
        {
            Text = "De onde vem a imagem do jogo?", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2),
        });
        _capturePanel.Children.Add(Muted("Tela inteira ou janela: o jogo roda neste PC. Placa de captura: o jogo vem do console (PS5, Xbox, Switch) ou de outro PC pelo cabo HDMI.", 11.5));
        _sourceChips.Margin = new Thickness(0, 6, 0, 4);
        BuildSourceChips();
        _capturePanel.Children.Add(_sourceChips);
        _displayPanel.Children.Add(_displayHost);
        _displayPanel.Visibility = Vis(_sourceTab == 0);
        _capturePanel.Children.Add(_displayPanel);
        _windowPanel.Visibility = Vis(_sourceTab == 1);
        _windowPanel.Children.Add(_windows);
        var windowRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var refresh = SmallButton("Atualizar lista", (_, _) => RefreshWindows());
        refresh.Margin = new Thickness(0, 0, 10, 4);
        refresh.Padding = new Thickness(10, 3, 10, 3);
        refresh.FontSize = 12;
        windowRow.Children.Add(refresh);
        windowRow.Children.Add(new TextBlock { Text = "Modo:", FontSize = 12, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
        windowRow.Children.Add(Chips(new[] { "Recorte da tela (jogos)", "Conteúdo da janela" }, _windowMode, i => _windowMode = i));
        _windowPanel.Children.Add(windowRow);
        _capturePanel.Children.Add(_windowPanel);
        _cardPanel.Visibility = Vis(_sourceTab == 2);
        _capturePanel.Children.Add(_cardPanel);
        _capturePanel.Children.Add(Muted("Esta é a captura padrão. Cada cena pode ter a sua própria tela ou janela (Fontes › ⋯ › Propriedades).", 11));
        _windows.Picked += _ => RefreshCaptureButton();

        _config.Children.Add(_top);
        Detach(_pending);
        _pending.Margin = new Thickness(0, 10, 0, 0);
        _config.Children.Add(_pending);
        RefreshDisplays();
    }

    /// <summary>Retângulos sobre a pré-visualização que mostram onde cada câmera e o QR do Pix vão aparecer.</summary>
    private void UpdateGhosts()
    {
        var items = new List<(string Label, int Corner, double Percent, double Aspect, int Camera)>();
        for (int i = 0; i < _s.StudioCameras.Count; i++)
            if (_s.StudioCameras[i].On) items.Add(($"Câmera {i + 1}", _s.StudioCameras[i].Corner, _s.StudioCameras[i].Percent, 9.0 / 16, i));
        if (_s.StudioPixOn) items.Add(("Pix", _s.StudioPixCorner, _s.StudioPixPercent, 1.25, -1));

        bool visible = _preview.Source is not null && _preview.ActualWidth > 40;
        while (_ghosts.Count > items.Count)
        {
            _previewHost.Children.Remove(_ghosts[^1]);
            _ghosts.RemoveAt(_ghosts.Count - 1);
        }
        while (_ghosts.Count < items.Count)
        {
            var ghost = new Border
            {
                IsHitTestVisible = false, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(2),
                Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
                Child = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            _ghosts.Add(ghost);
            _previewHost.Children.Add(ghost);
        }

        for (int i = 0; i < items.Count; i++)
        {
            var (label, corner, percent, aspect, camera) = items[i];
            corner = Math.Clamp(corner, 0, 3);
            bool overlaps = items.Where((o, j) => j != i && Math.Clamp(o.Corner, 0, 3) == corner).Any();
            var ghost = _ghosts[i];
            ghost.Visibility = Vis(visible);
            ghost.BorderBrush = Brush(overlaps ? "WarnBrush" : "AccentBrush");
            ghost.Background = CameraGhostBrush(camera) ?? new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)); // com o retrato da câmera, o usuário vê o que vai aparecer
            ghost.ToolTip = overlaps ? "Está no mesmo canto de outra camada: uma vai cobrir a outra." : null;
            if (ghost.Child is TextBlock text)
            {
                text.Text = label;
                text.Foreground = Brush(overlaps ? "WarnBrush" : "AccentBrush");
            }

            double width = _preview.ActualWidth * Math.Clamp(percent, 8, 40) / 100.0;
            bool live = camera >= 0 && CameraGhostBrush(camera) is not null;
            if (live && _s.StudioCameras[camera].Name is { } liveName && _camStills.TryGetValue(liveName, out var liveFrame) && liveFrame.PixelWidth > 0)
                aspect = liveFrame.PixelHeight / (double)liveFrame.PixelWidth;   // a proporção verdadeira da câmera, como vai aparecer no vídeo
            ghost.Width = Math.Max(24, width);
            ghost.Height = Math.Max(14, width * aspect);
            if (ghost.Child is TextBlock label2) label2.Visibility = Vis(!live);
            if (live && !overlaps) ghost.BorderBrush = _s.StudioCameras[camera].Frame ? Brush("AccentBrush") : Brushes.Transparent;
            ghost.Margin = new Thickness(Math.Max(4, _preview.ActualWidth / 80));
            ghost.HorizontalAlignment = corner is 0 or 2 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            ghost.VerticalAlignment = corner is 0 or 1 ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        }
    }

    private PixelRect CurrentArea()
    {
        if (SceneCardName() is { } sceneCard) return CardSourceFor(sceneCard).Area;
        if (SceneLinkSource() is { } sceneLink) return sceneLink.Area;
        if (_sourceTab == 2) return CardSource()?.Area ?? new PixelRect(0, 0, 1920, 1080);
        if (_sourceTab == 0)
        {
            var displays = _displayList;
            return displays.Count == 0 ? new PixelRect(0, 0, ScreenInfo.Primary.Width, ScreenInfo.Primary.Height)
                                       : displays[Math.Clamp(_displayIndex, 0, displays.Count - 1)].Bounds;
        }

        return _windows.Selected >= 0 && _windows.Selected < _windowList.Count
            ? _windowList[_windows.Selected].Bounds
            : new PixelRect(0, 0, ScreenInfo.Primary.Width, ScreenInfo.Primary.Height);
    }

    /// <summary>Mostra na pré-visualização o efeito dos filtros da aba Imagem (brilho, contraste, cor, gama e vinheta), na hora.</summary>
    private BitmapSource ApplyScreenFilter(BitmapSource source)
    {
        var filter = CurrentFilter();
        if (filter.IsNeutral) return source;
        try
        {
            var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int w = converted.PixelWidth, h = converted.PixelHeight, stride = w * 4;
            var pixels = new byte[stride * h];
            converted.CopyPixels(pixels, stride, 0);
            ColorPreview.Apply(pixels, w, h, stride, filter);
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            result.Freeze();
            return result;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { return source; }
    }

    private async Task UpdatePreviewAsync()
    {
        if (_previewBusy || AppServices.Recorder.IsRecording) return;
        if (SyncScreenFeed()) return;   // a prévia da tela já vem pela placa de vídeo, ao vivo
        // no ar, a prévia vem do próprio vídeo (imagem "No ar"); copiar a tela do jogo trava o jogo e a gravação.
        // Só no modo estúdio (prévia de outra cena) ainda copia, a cada 2 segundos.
        if (_studio.IsRunning && (!_s.StudioSceneStudioMode && _studio.Session.ProgramFrame is not null || ++_previewTick % 20 != 0)) return;
        _previewBusy = true;
        try
        {
            PixelRect area;
            IntPtr? gdi = null;
            if (SceneGrabTarget() is { } own)
            {
                // a cena escolhida tem a sua própria tela ou janela
                if (own.Problem is not null)
                {
                    _preview.Source = null;
                    _previewNote.Text = own.Problem;
                    UpdateGhosts();
                    return;
                }
                area = own.Area;
                gdi = own.Gdi;
            }
            else if (SceneLinkSource() is { } sceneLink)
            {
                // a cena usa o PC do jogo pela rede: a prévia vem do vídeo que chega (SyncScreenFeed)
                _preview.Source = null;
                _previewNote.Text = "Esperando a imagem de " + sceneLink.Description.Replace("PC na rede: ", "") + "...";
                UpdateGhosts();
                return;
            }
            else if (SceneCardName() is { } sceneCard)
            {
                // a cena usa uma placa de captura: a prévia vem do próprio vídeo da placa (SyncScreenFeed)
                _preview.Source = null;
                _previewNote.Text = "Abrindo a placa de captura " + sceneCard + "...";
                UpdateGhosts();
                return;
            }
            else if (_sourceTab == 0)
            {
                area = CurrentArea();
            }
            else if (_sourceTab == 2)
            {
                // placa de captura: a prévia vem do próprio vídeo da placa (SyncScreenFeed)
                _preview.Source = null;
                _previewNote.Text = CardName() is null ? "Escolha a placa de captura." : "Abrindo a placa de captura...";
                UpdateGhosts();
                return;
            }
            else
            {
                if (_windows.Selected < 0 || _windows.Selected >= _windowList.Count)
                {
                    _preview.Source = null;
                    _previewNote.Text = "Escolha uma janela para ver a pré-visualização.";
                    UpdateGhosts();
                    return;
                }
                var w = _windowList[_windows.Selected];
                area = w.Bounds;
                if (_windowMode == 1) gdi = w.Handle;
            }

            var frame = await Task.Run(() => MBExtreme.UI.Recording.CapturePreview.Grab(area, gdi));
            if (frame is null)
            {
                _preview.Source = null;
                _previewNote.Text = "Não foi possível mostrar a pré-visualização desta origem.";
                UpdateGhosts();
                return;
            }

            var shown = ApplyScreenFilter(frame.Image);
            _preview.Source = shown;
            _lastFrame = shown;
            UpdateVerticalLive();
            _previewNote.Text = frame.MostlyBlack
                ? "A imagem saiu preta. Em jogos, use \"Recorte da tela\"; em programas comuns, \"Conteúdo da janela\"."
                : "É assim que o vídeo vai sair (imagem reduzida, atualizada várias vezes por segundo).";
            _previewNote.Foreground = Brush(frame.MostlyBlack ? "WarnBrush" : "MutedBrush");
            UpdateGhosts();
        }
        finally
        {
            _previewBusy = false;
        }
    }

    // ---- configurações em abas

    private void BuildEngine()
    {
        _tabAdvanced.Children.Add(Heading("Motor de vídeo"));
        _tabAdvanced.Children.Add(CardOf(_engineStatus));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(SmallButton("Testar os codificadores da placa de novo", async (_, _) => await DetectAsync()));
        _tabAdvanced.Children.Add(buttons);
    }

    private void BuildVideo()
    {
        Detach(_qualityEncoder);
        _tabVideo.Children.Clear();
        _tabVideo.Children.Add(ModeCards(live: false));
        int keepVideo = _tabVideo.Children.Count;

        _tabVideo.Children.Add(Field("Resolução", Chips(Resolutions.Select(r => r.Name).ToList(), Math.Clamp(_s.StudioResolution, 0, Resolutions.Length - 1), i => { _s.StudioResolution = i; UpdatePlan(); })));
        _tabVideo.Children.Add(Field("Quadros por segundo", Chips(FpsOptions.Select(f => f + " fps").ToList(), Math.Max(0, Array.IndexOf(FpsOptions, _s.StudioFps)), i => { _s.StudioFps = FpsOptions[i]; UpdatePlan(); })));
        _tabVideo.Children.Add(Field("Taxa de vídeo", Chips(BitrateOptions.Select(b => b == 0 ? "Auto" : b + " Mbps").ToList(),
            Math.Max(0, Array.IndexOf(BitrateOptions, _s.StudioBitrateMbps)), i => { _s.StudioBitrateMbps = BitrateOptions[i]; UpdatePlan(); })));
        _tabVideo.Children.Add(Field("Formato do arquivo", Chips(new[] { "MKV (mais seguro)", "MP4" }, _s.StudioMp4 ? 1 : 0, i => _s.StudioMp4 = i == 1)));
        _tabVideo.Children.Add(Field("Codificador (codec)", _qualityEncoder));
        _tabVideo.Children.Add(Field("Esforço do codificador", Chips(new[] { "Rápido (leve no jogo)", "Equilibrado", "Qualidade" }, Math.Clamp(_s.StudioEncoderQuality, 0, 2), i => _s.StudioEncoderQuality = i)));
        _tabVideo.Children.Add(Muted("Ao transmitir, a resolução, os quadros e a taxa seguem o padrão da plataforma (aba Transmissão); a gravação e o replay usam o mesmo vídeo.", 11));
        if (_encoders.Count > 0) BuildEncoderChoice();
        FoldDetails(_tabVideo, keepVideo, live: false);
    }

    private void BuildAudio()
    {
        _tabAudio.Children.Add(new AudioMixerPanel(_s, _studio,
            () => _outputs.Selected > 0 && _outputs.Selected - 1 < _outList.Count ? _outList[_outputs.Selected - 1].Id : null,
            () => _mics.Selected > 0 && _mics.Selected - 1 < _micList.Count ? _micList[_mics.Selected - 1].Id : null,
            KnownGames, OpenAudioFilters));

        var columns = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition());

        var system = Check("Gravar o som do PC");
        system.ToolTip = "Jogo, música, Discord: tudo que toca no PC.";
        system.IsChecked = _s.StudioSystemAudio;
        system.Click += (_, _) => _s.StudioSystemAudio = system.IsChecked == true;
        var left = new StackPanel();
        left.Children.Add(system);
        left.Children.Add(Muted("Saída de som:", 11));
        left.Children.Add(_outputs);
        var leftCard = CardOf(left);
        leftCard.Margin = new Thickness(0, 0, 6, 0);
        leftCard.Padding = new Thickness(10, 8, 10, 8);
        columns.Children.Add(leftCard);

        var mic = Check("Gravar o microfone");
        mic.IsChecked = _s.StudioMicAudio;
        mic.Click += (_, _) => _s.StudioMicAudio = mic.IsChecked == true;
        var right = new StackPanel();
        right.Children.Add(mic);
        right.Children.Add(Muted("Microfone:", 11));
        right.Children.Add(_mics);
        var rightCard = CardOf(right);
        rightCard.Margin = new Thickness(6, 0, 0, 0);
        rightCard.Padding = new Thickness(10, 8, 10, 8);
        Grid.SetColumn(rightCard, 1);
        columns.Children.Add(rightCard);
        _tabAudio.Children.Add(columns);

        _audioProHost.Child = BuildAudioPro();
        _audioFilters.Children.Clear();
        _audioFilters.Children.Add(_audioProHost);
        var voice = Field("Voz do microfone", Chips(new[] { "Natural", "Reduzir ruído", "Voz de estúdio" }, Math.Clamp(_s.StudioVoiceEffect, 0, 2), i =>
        {
            _s.StudioVoiceEffect = i;
            _studio.SetVoice((VoiceEffect)i);   // vale na hora, mesmo com o estúdio no ar
        }), 130);
        voice.Margin = new Thickness(0, 10, 0, 0);
        voice.ToolTip = "Reduzir ruído corta ronco de ventilador e chiado e abaixa o som entre as falas; Voz de estúdio ainda realça a voz e nivela o volume. Para ruído forte (teclado alto, vozes ao fundo) o resultado é mais simples que o do NVIDIA Broadcast. Eco da sala não é removido.";
        _audioFilters.Children.Add(voice);

        var quality = Field("Qualidade do áudio", Chips(AudioKbpsOptions.Select(k => k + " kbps").ToList(),
            Math.Max(0, Array.IndexOf(AudioKbpsOptions, _s.StudioAudioKbps)), i => { _s.StudioAudioKbps = AudioKbpsOptions[i]; UpdatePlan(); }));
        quality.ToolTip = "160 kbps é o ideal para a maioria. Ao transmitir, a plataforma limita (Twitch até 160 kbps). Se desmarcar o som do PC e o microfone, o vídeo sai sem áudio.";
        _tabAudio.Children.Add(quality);
        RefreshAudioDevices();
    }

    /// <summary>Quem usava a opção de uma câmera só passa a ter uma câmera na lista nova.</summary>
    private void MigrateCamera()
    {
        if (_s.StudioCameras.Count == 0 && _s.StudioCameraName is { Length: > 0 } name)
        {
            _s.StudioCameras.Add(new StudioCameraSetting { Name = name, Corner = _s.StudioCameraCorner, Percent = _s.StudioCameraPercent, Frame = _s.StudioCameraFrame, On = _s.StudioCameraOn });
            _s.StudioCameraName = null;
            _s.StudioCameraOn = false;
            _s.Save();
        }
    }

    /// <summary>Passa a altura escolhida para as câmeras; com <paramref name="reopen"/>, reabre as que estão abertas no novo tamanho (fora da gravação).</summary>
    private void ApplyCameraQuality(bool reopen)
    {
        CameraSource.PreferredHeight = Math.Clamp(_s.StudioCameraMaxHeight, 480, CameraRelayPlan.MaxHeight);
        if (!reopen) return;
        CameraSource.Modes.Clear();   // o modo de cada câmera é escolhido de novo no próximo uso
        if (_studio.IsRunning) return;  // no ar, vale na próxima vez que a câmera abrir
        foreach (var cam in _relaySignatures.Keys.ToList()) RetryCamera(cam);
    }

    private void RebuildCameras()
    {
        _tabCamera.Children.Clear();
        var head = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        var find = SmallButton("Procurar câmeras", async (_, _) => await FindCamerasAsync());
        find.Margin = new Thickness(0, 0, 8, 4);
        head.Children.Add(find);
        var add = SmallButton("+ Adicionar câmera", (_, _) => AddCamera());
        add.Margin = new Thickness(0, 0, 8, 4);
        add.IsEnabled = _s.StudioCameras.Count < StudioCommand.MaxCameras;
        head.Children.Add(add);
        var phone = SmallButton("Celular como câmera", (_, _) => ShowEditor("Usar o celular como câmera", BuildPhoneCameraCard() as FrameworkElement ?? new StackPanel()));
        phone.Margin = new Thickness(0, 0, 8, 4);
        head.Children.Add(phone);
        head.Children.Add(Help($"Até {StudioCommand.MaxCameras} câmeras ao mesmo tempo, cada uma num canto; cada câmera física só aparece uma vez. " +
            "Os retângulos na pré-visualização mostram onde cada uma vai ficar (laranja = duas no mesmo canto). A câmera precisa estar livre: feche outros programas que a usam. " +
            "Câmeras virtuais (OBS, NVIDIA Broadcast, celular) aparecem na lista como qualquer outra. Dá para ligar e desligar com a transmissão no ar (a captura reinicia por alguns segundos)."));
        _tabCamera.Children.Add(head);

        // qualidade: a maior resolução que cada câmera entrega (até 4K) ou menos, para PC mais fraco
        int[] heights = { CameraRelayPlan.MaxHeight, 1080, 720 };
        int qualityIndex = Math.Max(0, Array.IndexOf(heights, _s.StudioCameraMaxHeight));
        var quality = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        quality.Children.Add(new TextBlock { Text = "Qualidade das câmeras: ", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 0, 6, 0) });
        quality.Children.Add(Chips(new List<string> { "Máxima (nativa, até 4K)", "Full HD", "720p (leve)" }, qualityIndex, i =>
        {
            if (_s.StudioCameraMaxHeight == heights[i]) return;
            _s.StudioCameraMaxHeight = heights[i];
            _s.Save();
            ApplyCameraQuality(reopen: true);
            SetStatus(i == 0 ? "Câmeras na resolução máxima de cada aparelho (até 4K). Se o PC ficar pesado, use Full HD." : $"Câmeras em {(i == 1 ? "Full HD" : "720p")}.", "OkBrush");
        }));
        _tabCamera.Children.Add(quality);

        if (_s.StudioCameras.Count == 0)
            _tabCamera.Children.Add(Muted("Nenhuma câmera adicionada. Clique em \"Procurar câmeras\" e depois em \"+ Adicionar câmera\".", 12));

        // câmeras lado a lado, cada uma num cartão baixo
        var row = new WrapPanel();
        for (int i = 0; i < _s.StudioCameras.Count; i++)
        {
            int index = i;
            var cam = _s.StudioCameras[i];

            var camNote = Muted("", 10.5);
            camNote.MaxWidth = 150;
            _camNotes[cam] = camNote;
            camNote.Text = CameraBusyWithRecording ? "Em uso pela gravação agora." : _ffmpegPath is null ? "Preparando o motor de vídeo..." : "";
            var camBox = new Border { Width = 150, Height = 84, CornerRadius = new CornerRadius(6), Background = LiveBrush(cam), BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(1) };
            var left = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            left.Children.Add(camBox);
            left.Children.Add(camNote);

            var right = new StackPanel();
            var top = new DockPanel();
            var remove = SmallButton("Remover", (_, _) => { _s.StudioCameras.RemoveAt(index); RebuildCameras(); UpdateGhosts(); });
            remove.Padding = new Thickness(8, 2, 8, 2);
            remove.FontSize = 11;
            DockPanel.SetDock(remove, Dock.Right);
            top.Children.Add(remove);
            var on = new CheckBox { Content = $"Câmera {i + 1}", IsChecked = cam.On, FontWeight = FontWeights.SemiBold, Foreground = Brush("TextBrush"), VerticalAlignment = VerticalAlignment.Center };
            on.Click += (_, _) => { cam.On = on.IsChecked == true; UpdateGhosts(); SyncScene(); };
            top.Children.Add(on);
            right.Children.Add(top);
            var device = CameraChoice(cam, () => { _failedSignature.Remove(cam); SyncCameraFeeds(); });
            if (device is FrameworkElement fe) fe.Margin = new Thickness(0, 4, 0, 2);
            right.Children.Add(device);

            // canto (quadradinho 2x2) e tamanho (barra), numa linha só
            var place = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var corners = CornerPicker(cam.Corner, c => { cam.Corner = c; UpdateGhosts(); });
            corners.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(corners, Dock.Left);
            place.Children.Add(corners);
            var sizeText = new TextBlock { Width = 36, FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(sizeText, Dock.Right);
            place.Children.Add(sizeText);
            var size = new Slider { Minimum = 8, Maximum = 30, Value = Math.Clamp(cam.Percent, 8, 30), TickFrequency = 1, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Tamanho da câmera (largura em % da tela)" };
            sizeText.Text = $"{size.Value:0}%";
            size.ValueChanged += (_, _) => { cam.Percent = (int)size.Value; sizeText.Text = $"{size.Value:0}%"; UpdateGhosts(); };
            place.Children.Add(size);
            right.Children.Add(place);

            var more = SmallButton("Ajustes", (_, _) => ShowEditor($"Câmera {index + 1}: ajustes", CameraExtras(cam)));
            more.Padding = new Thickness(8, 2, 8, 2);
            more.FontSize = 11;
            more.HorizontalAlignment = HorizontalAlignment.Left;
            more.Margin = new Thickness(0, 4, 0, 0);
            more.ToolTip = "Moldura, qualidade da imagem e espelho.";
            right.Children.Add(more);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(left);
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            var border = CardOf(grid);
            border.Width = 440;
            border.Padding = new Thickness(10, 8, 10, 8);
            border.Margin = new Thickness(0, 0, 10, 10);
            border.CornerRadius = new CornerRadius(12);
            row.Children.Add(border);
        }
        _tabCamera.Children.Add(row);
    }

    /// <summary>Moldura, qualidade da imagem, espelho e "tentar de novo" de uma câmera (ficam na janela Ajustes para o cartão ficar baixo).</summary>
    private FrameworkElement CameraExtras(StudioCameraSetting cam)
    {
        var panel = new StackPanel();
        var frame = new CheckBox { Content = "Moldura em volta da câmera", IsChecked = cam.Frame, Foreground = Brush("TextBrush") };
        frame.Click += (_, _) => { cam.Frame = frame.IsChecked == true; UpdateGhosts(); };
        panel.Children.Add(Field("Moldura", frame, 130));
        panel.Children.Add(Field("Qualidade da imagem", Chips(ImageFilter.Presets.Select(p => p.Name).ToList(), Math.Clamp(cam.Preset, 0, ImageFilter.Presets.Count - 1), c => cam.Preset = c), 130));
        var mirror = new CheckBox { Content = "Espelhar (como um espelho)", IsChecked = cam.Mirror, Foreground = Brush("TextBrush") };
        mirror.Click += (_, _) => cam.Mirror = mirror.IsChecked == true;
        panel.Children.Add(Field("Espelho", mirror, 130));
        var retry = SmallButton("Tentar ligar a imagem de novo", (_, _) => RetryCamera(cam));
        retry.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(Field("Imagem ao vivo", retry, 130));
        return panel;
    }

    private UIElement CameraChoice(StudioCameraSetting cam, Action? changed = null)
    {
        if (CameraSource.IsStream(cam.Name)) return Muted("Câmera pela rede: " + CameraSource.Display(cam.Name!), 12);
        if (_cameraList.Count == 0)
            return Muted(_ffmpegPath is null ? "Preparando o motor de vídeo... (as câmeras aparecem em seguida)" : cam.Name is { Length: > 0 } ? cam.Name + " (clique em Procurar câmeras)" : "Clique em \"Procurar câmeras\".", 12);
        var names = _cameraList.ToList();
        if (cam.Name is { Length: > 0 } saved && !names.Contains(saved)) names.Insert(0, saved + " (não encontrada)");
        int selected = cam.Name is null ? -1 : Math.Max(0, names.FindIndex(n => n == cam.Name || n == cam.Name + " (não encontrada)"));
        if (selected < 0) { cam.Name = names[0]; selected = 0; }
        return Chips(names, selected, i => { cam.Name = names[i].Replace(" (não encontrada)", ""); changed?.Invoke(); });
    }

    private void AddCamera()
    {
        if (_s.StudioCameras.Count >= StudioCommand.MaxCameras) return;
        string? name = _cameraList.FirstOrDefault(n => _s.StudioCameras.All(c => c.Name != n));
        int[] corners = { 3, 1, 2, 0 };
        _s.StudioCameras.Add(new StudioCameraSetting { Name = name, Corner = corners[_s.StudioCameras.Count % corners.Length], Percent = _s.StudioCameras.Count == 0 ? 22 : 15 });
        RebuildCameras();
        UpdateGhosts();
        if (name is null) SetStatus("Clique em \"Procurar câmeras\" para listar as câmeras do PC.", "WarnBrush");
    }

    private async Task FindCamerasAsync()
    {
        _ffmpegPath ??= await Task.Run(FfmpegRecorder.Locate);
        if (_ffmpegPath is null)
        {
            SetStatus("O motor de vídeo ainda está sendo preparado. Aguarde alguns segundos.", "WarnBrush");
            return;
        }

        string path = _ffmpegPath;
        SetStatus("Procurando câmeras...");
        _cameraList = await Task.Run(() => FfmpegRecorder.ListCameras(path));
        RebuildCameras();
        SetStatus(_cameraList.Count == 0 ? "Nenhuma câmera encontrada. Conecte uma e tente de novo." : $"{_cameraList.Count} câmera(s) encontrada(s).", _cameraList.Count == 0 ? "WarnBrush" : "OkBrush");
    }

    // ---------------------------------------------------------------- estatísticas da transmissão

    private readonly TextBlock _statsViewsNumber = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };

    /// <summary>Público, como na maquete: quem assiste agora (grande, amarelo), um gráfico pequeno e as visualizações.</summary>
    private void BuildStatsCard()
    {
        var panel = new StackPanel();
        Grid Line(string label, TextBlock value)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = label, FontSize = 13, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(value, 1);
            g.Children.Add(value);
            return g;
        }

        _statsViewers.FontSize = 22;
        _statsViewers.FontWeight = FontWeights.Bold;
        _statsViewers.Foreground = Yellow;
        _statsViewers.HorizontalAlignment = HorizontalAlignment.Right;
        _statsViewers.Text = "—";
        _statsViewsNumber.Text = "—";
        panel.Children.Add(Line("Assistindo agora", _statsViewers));
        _viewerChart.FormatMax = v => $"{v:0}";
        _viewerChart.Height = 60;
        _viewerChart.Margin = new Thickness(0, 6, 0, 6);
        panel.Children.Add(_viewerChart);
        panel.Children.Add(Line("Visualizações", _statsViewsNumber));
        _statsLine.Foreground = Brush("MutedBrush");
        _statsError.Foreground = Brush("WarnBrush");
        panel.Children.Add(_statsLine);
        panel.Children.Add(_statsError);

        _statsCard.Style = (Style)FindResource("Card");
        _statsCard.Padding = new Thickness(14, 12, 14, 12);
        _statsCard.CornerRadius = new CornerRadius(12);
        _statsCard.Margin = new Thickness(0);
        _statsCard.Child = panel;
        Body.Children.Add(_statsCard);
    }

    private void BuildStatsTab()
    {
        _tabStats.Children.Clear();
        foreach (var box in new FrameworkElement[] { _statsKey, _statsId, _twitchId, _twitchSecret, _statsTest }) Detach(box);

        var on = Check("Mostrar o público na coluna da direita", "Quem assiste agora e o total de visualizações, com um gráfico pequeno.");
        on.IsChecked = _s.StudioStatsOn;
        on.Click += (_, _) => { _s.StudioStatsOn = on.IsChecked == true; UpdateStatsVisibility(); };
        _tabStats.Children.Add(on);
        _tabStats.Children.Add(Muted("Precisa da chave do SEU canal (grátis), em Live › Contas e chaves.", 11));

        _syncingId = true;
        _statsId.Text = _s.StudioChatId;
        _syncingId = false;
        _statsId.TextChanged -= StatsIdChanged;
        _statsId.TextChanged += StatsIdChanged;
        _tabStats.Children.Add(Field("Canal ou live", _statsId, 140));
        _statsId.ToolTip = "YouTube: código ou endereço da live (aparece depois de v= ou no painel de transmissão). Twitch: nome do seu canal. É o mesmo campo do chat.";

        var test = SmallButton("Testar agora", async (_, _) => await RefreshStatsAsync(true));
        test.Margin = new Thickness(0, 10, 0, 0);
        test.HorizontalAlignment = HorizontalAlignment.Left;
        _tabStats.Children.Add(test);
        _statsTest.Foreground = Brush("MutedBrush");
        _tabStats.Children.Add(_statsTest);

        var manage = SmallButton("Abrir o painel da plataforma", (_, _) => OpenManagePage());
        manage.HorizontalAlignment = HorizontalAlignment.Left;
        manage.Margin = new Thickness(0, 4, 0, 0);
        _tabStats.Children.Add(manage);
        manage.ToolTip = "Título, categoria, privacidade e atraso da live mudam no painel da plataforma. Facebook e outros servidores só mostram números lá.";
        BuildAccounts();
    }

    private void StatsIdChanged(object? sender, TextChangedEventArgs e)
    {
        if (_syncingId) return;
        _syncingId = true;
        _s.StudioChatId = _statsId.Text.Trim();
        _chatId.Text = _statsId.Text;
        _syncingId = false;
    }

    private void TwitchIdChanged(object? sender, TextChangedEventArgs e) => _s.StudioTwitchClientId = _twitchId.Text.Trim();

    private void StatsSecretChanged(object sender, RoutedEventArgs e)
    {
        try
        {
            _s.StudioYouTubeKeyProtected = _statsKey.Password.Length > 0 ? SecretStore.Protect(_statsKey.Password) : null;
            _s.StudioTwitchSecretProtected = _twitchSecret.Password.Length > 0 ? SecretStore.Protect(_twitchSecret.Password) : null;
        }
        catch (CryptographicException)
        {
            SetStatus("Não foi possível guardar a chave com segurança; ela vale só até fechar o programa.", "WarnBrush");
        }
    }

    private void UpdateStatsVisibility()
    {
        bool streaming = _studio.IsRunning && _studio.Config?.Stream is not null;
        _statsCard.Visibility = Vis(_s.StudioStatsOn && (streaming || _hasStats));
    }

    private async Task RefreshStatsAsync(bool manual)
    {
        if (_statsBusy) return;
        var service = CurrentService();
        if (service is StreamService.Facebook or StreamService.Custom)
        {
            if (manual) ShowStatsError("Esta plataforma não libera estatísticas por aqui. Use \"Abrir o painel da plataforma\".");
            return;
        }

        _statsBusy = true;
        try
        {
            var result = service == StreamService.YouTube
                ? await _stats.QueryYouTubeAsync(_statsId.Text, _statsKey.Password, CancellationToken.None)
                : await _stats.QueryTwitchAsync(_statsId.Text, _twitchId.Text, _twitchSecret.Password, CancellationToken.None);
            if (result.Stats is { } stats) ShowStats(stats);
            else ShowStatsError(result.Error ?? "Não foi possível consultar.");
        }
        finally
        {
            _statsBusy = false;
        }
    }

    private static string Count(long? value) => value is { } v ? v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) : "—";

    private void ShowStats(LiveStats stats)
    {
        _hasStats = true;
        _statsError.Visibility = Visibility.Collapsed;
        if (stats.IsLive && stats.Viewers is { } now)
        {
            _viewers.Add(now);
            _viewerChart.Update(_viewers.Values.ToList());
            _statsViewers.Text = Count(now);
            _statsViewers.FontSize = 26;
            _statsViewers.Foreground = Yellow;
        }
        else
        {
            _statsViewers.Text = "—";
            _statsViewers.FontSize = 26;
            _statsViewers.Foreground = Brush("MutedBrush");
            _statsLine.Text = stats.IsLive ? "A plataforma ainda não informou quem assiste." : "Fora do ar na plataforma.";
        }

        var parts = new List<string>();
        // só o essencial, como no painel da live do YouTube: quem assiste agora e o total de visualizações
        _statsViewsNumber.Text = Count(stats.TotalViews);
        if (stats.TotalViews is null && _viewers.Values.Count > 0) parts.Add($"pico de {Count(_viewers.Peak)} assistindo");
        if (stats.IsLive && stats.Viewers is not null) _statsLine.Text = string.Join("  ·  ", parts);

        string title = stats.Title.Length == 0 ? "" : stats.Title + (stats.Category.Length > 0 ? " · " + stats.Category : "");
        _statsTitle.Text = title;
        _statsTitle.Visibility = Visibility.Collapsed;
        _statsTest.Text = "✓ " + stats.Platform + " respondeu" + (stats.IsLive ? " (ao vivo)." : " (canal fora do ar).");
        _statsTest.Foreground = Brush("OkBrush");
        UpdateStatsVisibility();
    }

    private void ShowStatsError(string text)
    {
        _statsError.Text = "⚠ " + text;
        _statsError.Visibility = Vis(_hasStats || _studio.IsRunning);
        _statsTest.Text = "⚠ " + text;
        _statsTest.Foreground = Brush("WarnBrush");
        if (!_hasStats && _studio.IsRunning && _studio.Config?.Stream is not null)
        {
            _statsViewers.Text = "—";
            _statsViewers.Foreground = Brush("MutedBrush");
            _statsLine.Text = "";
            _statsTitle.Visibility = Visibility.Collapsed;
            _statsCard.Visibility = Vis(_s.StudioStatsOn);
            _statsError.Visibility = Visibility.Visible;
        }
    }

    private void OpenManagePage()
    {
        string? url = LiveStatsService.ManageUrl(CurrentService(), _statsId.Text);
        if (url is null) { SetStatus("Este servidor não tem painel conhecido. Abra o site da plataforma onde você transmite.", "WarnBrush"); return; }
        OpenWeb(url);
    }

    private static void OpenWeb(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Win32Exception) { }
    }

    // ---------------------------------------------------------------- imagem (filtros)

    private ImageFilter CurrentFilter() => new ImageFilter(_s.StudioFilterBrightness, _s.StudioFilterContrast, _s.StudioFilterSaturation, _s.StudioFilterGamma, _s.StudioFilterSharpness, _s.StudioFilterDenoise, false, _s.StudioFilterVignette).Clamped();

    private static ImageFilter PresetFilter(int preset, bool mirror)
    {
        var f = ImageFilter.Presets[Math.Clamp(preset, 0, ImageFilter.Presets.Count - 1)].Filter;
        return f with { Mirror = mirror };
    }

    private IEnumerable<string> KnownGames()
    {
        var games = new List<string>(AppServices.Boost.Settings.GameProcesses);
        if (_studio.Config?.GameName is { Length: > 0 } running) games.Add(running);
        return games;
    }

    private void BuildImage()
    {
        _tabImage.Children.Clear();
        _tabImage.Children.Add(Muted("Ajustes de cor e nitidez da tela ou janela capturada, aplicados antes dos textos e das câmeras. Eles usam o processador (a captura passa a ser redimensionada e tratada por software); em PC fraco prefira \"Original\".", 11));

        int current = ImageFilter.Presets.ToList().FindIndex(p => Math.Abs(p.Filter.Brightness - _s.StudioFilterBrightness) < 0.001 && Math.Abs(p.Filter.Contrast - _s.StudioFilterContrast) < 0.001
            && Math.Abs(p.Filter.Saturation - _s.StudioFilterSaturation) < 0.001 && Math.Abs(p.Filter.Gamma - _s.StudioFilterGamma) < 0.001
            && Math.Abs(p.Filter.Sharpness - _s.StudioFilterSharpness) < 0.001 && p.Filter.Denoise == _s.StudioFilterDenoise && p.Filter.Vignette == _s.StudioFilterVignette);
        _tabImage.Children.Add(Field("Predefinição", Chips(ImageFilter.Presets.Select(p => p.Name).ToList(), current, i =>
        {
            var f = ImageFilter.Presets[i].Filter;
            _s.StudioFilterBrightness = f.Brightness; _s.StudioFilterContrast = f.Contrast; _s.StudioFilterSaturation = f.Saturation;
            _s.StudioFilterGamma = f.Gamma; _s.StudioFilterSharpness = f.Sharpness; _s.StudioFilterDenoise = f.Denoise; _s.StudioFilterVignette = f.Vignette;
            BuildImage();
        })));
        if (current >= 0) _tabImage.Children.Add(Field("", Muted(ImageFilter.Presets[current].Description, 11)));

        double[] bright = { -0.1, -0.05, 0, 0.05, 0.1 };
        double[] contrast = { 0.9, 1.0, 1.1, 1.2, 1.3 };
        double[] saturation = { 0.7, 1.0, 1.2, 1.4, 1.7 };
        double[] sharp = { 0, 0.4, 0.8, 1.2, 1.6 };
        _tabImage.Children.Add(Field("Brilho", Levels(bright, _s.StudioFilterBrightness, v => _s.StudioFilterBrightness = v, v => v == 0 ? "normal" : v > 0 ? $"+{v * 100:0}" : $"{v * 100:0}")));
        _tabImage.Children.Add(Field("Contraste", Levels(contrast, _s.StudioFilterContrast, v => _s.StudioFilterContrast = v, v => $"{v:0.0}")));
        _tabImage.Children.Add(Field("Cores (saturação)", Levels(saturation, _s.StudioFilterSaturation, v => _s.StudioFilterSaturation = v, v => $"{v:0.0}")));
        _tabImage.Children.Add(Field("Nitidez", Levels(sharp, _s.StudioFilterSharpness, v => _s.StudioFilterSharpness = v, v => v == 0 ? "desligada" : $"{v:0.0}")));
        _tabImage.Children.Add(Field("Reduzir chiado", Chips(new[] { "Desligado", "Leve", "Médio", "Forte" }, Math.Clamp(_s.StudioFilterDenoise, 0, 3), i => _s.StudioFilterDenoise = i)));
        _tabImage.Children.Add(Field("Vinheta (escurece os cantos)", Chips(new[] { "Desligada", "Leve", "Média", "Forte" }, Math.Clamp(_s.StudioFilterVignette, 0, 3), i => _s.StudioFilterVignette = i)));
        _tabImage.Children.Add(Muted("Para as câmeras, escolha a qualidade e o espelho na aba Câmeras (cada câmera tem o seu). Desfocar o fundo, enquadramento automático e contato visual exigem reconhecer a pessoa na imagem (inteligência artificial) e ainda não existem aqui. Quem tem placa NVIDIA pode usar o NVIDIA Broadcast: a \"câmera virtual\" dele aparece na lista de câmeras como qualquer outra.", 11));
    }

    /// <summary>Botões com alguns níveis de um ajuste; o mais próximo do valor atual fica marcado.</summary>
    private WrapPanel Levels(double[] values, double current, Action<double> set, Func<double, string> label)
    {
        int nearest = 0;
        for (int i = 1; i < values.Length; i++) if (Math.Abs(values[i] - current) < Math.Abs(values[nearest] - current)) nearest = i;
        return Chips(values.Select(label).ToList(), nearest, i => set(values[i]));
    }

    // ---------------------------------------------------------------- canal (identidade e camadas)

    private ChannelProfile Profile() => new(_s.StudioChannelName, _s.StudioPresenter, _s.StudioTagline, _s.StudioChannelLogo, _s.StudioChannelTheme);

    private static string OverlayPath(string name) => System.IO.Path.Combine(OverlayFolder, name);

    /// <summary>
    /// Lista dos overlays (como na maquete): logo, Pix, abertura e letreiro com o nome, cada um com o estado e o atalho para ajustar.
    /// Ligar e desligar fica no ajuste de cada um (logo abaixo, ou na aba Pix).
    /// </summary>
    private UIElement OverlayList()
    {
        // camadas: a caixinha é o "olho" (mostrar/esconder na hora); Ajustar leva às opções daquele overlay
        var table = new CompactTable(new[] { new TableColumn("Camada"), new TableColumn("O que mostra", 240), new TableColumn("Estado", 100), new TableColumn("", 90, HorizontalAlignment.Right) })
            { Margin = new Thickness(0, 0, 0, 12) };
        TableRow Row(string title, string detail, bool on, string glyph, Action<bool> set, Action edit)
        {
            var b = new Button { Content = "Ajustar", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(9, 1, 9, 2), FontSize = 11.5 };
            b.Click += (_, _) => edit();
            var box = new CheckBox { IsChecked = on, ToolTip = "Mostrar ou esconder" };
            box.Click += (_, _) =>
            {
                set(box.IsChecked == true);
                _s.Save();
                UpdateGhosts();
                Dispatcher.BeginInvoke(new Action(BuildChannel));
            };
            return new TableRow(box, CompactTable.Glyph(glyph, on ? "AccentBrush" : "MutedBrush"), new object[]
            {
                title, detail, CompactTable.Badge(on ? "Visível" : "Oculto", on ? "OkBrush" : "MutedBrush"), b,
            });
        }
        table.SetRows(new[]
        {
            Row("Logo do canal", "marca d'água no canto", _s.StudioLogoOn, "\uE8B9", v => _s.StudioLogoOn = v, () => _logoPreview.BringIntoView()),
            Row("Letreiro com o nome", "faixa com nome e chamada", _s.StudioLowerOn, "\uE8D2", v => _s.StudioLowerOn = v, () => _lowerPreview.BringIntoView()),
            Row("Pix", "QR Code e chave para doações", _s.StudioPixOn, "\uE8C7", v => { _s.StudioPixOn = v; BuildPixCard(); }, () => _selectTab?.Invoke(6)),
            Row("Abertura", "vinheta no começo", _s.StudioIntroOn, "\uE768", v => _s.StudioIntroOn = v, () => _introPreview.BringIntoView()),
            Row("Chat e extras", "chat na tela e alertas", _s.StudioChatAuto, "\uE8BD", v => _s.StudioChatAuto = v, () => _selectTab?.Invoke(12)),
        });
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Camadas · a de cima fica na frente", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(table);
        return panel;
    }

    private void BuildChannel()
    {
        _tabChannel.Children.Clear();
        foreach (var box in new FrameworkElement[] { _chName, _chPresenter, _chTagline, _introPreview, _lowerPreview, _logoPreview }) Detach(box);
        _tabChannel.Children.Add(OverlayList());

        // ---- identidade
        var identity = new StackPanel();
        identity.Children.Add(Muted("Cadastre o canal uma vez: com isso o programa desenha a entrada, a faixa com o nome e a marca d'água, com as cores do canal.", 11));
        _chName.Text = _s.StudioChannelName;
        _chPresenter.Text = _s.StudioPresenter;
        _chTagline.Text = _s.StudioTagline;
        foreach (var box in new[] { _chName, _chPresenter, _chTagline }) { box.TextChanged -= ChannelChanged; box.TextChanged += ChannelChanged; }
        identity.Children.Add(Field("Nome do canal", _chName, 140));
        identity.Children.Add(Field("Apresentador", _chPresenter, 140));
        identity.Children.Add(Field("Frase do canal", _chTagline, 140));
        var logoRow = new WrapPanel();
        var pick = SmallButton("Escolher o logo...", (_, _) => PickLogo());
        pick.Margin = new Thickness(0, 0, 8, 4);
        logoRow.Children.Add(pick);
        var clear = SmallButton("Tirar o logo", (_, _) => { _s.StudioChannelLogo = null; RefreshChannelPreview(); });
        clear.Margin = new Thickness(0, 0, 8, 4);
        logoRow.Children.Add(clear);
        identity.Children.Add(Field("Logo", logoRow, 140));
        identity.Children.Add(Field("Cor do canal", Chips(OverlayArt.Themes.Select(t => t.Name).ToList(), Math.Clamp(_s.StudioChannelTheme, 0, OverlayArt.Themes.Length - 1), i => { _s.StudioChannelTheme = i; RefreshChannelPreview(); }), 140));

        // ---- entrada
        var introPanel = new StackPanel();
        var intro = new CheckBox { Content = "Mostrar o cartão de abertura quando a transmissão começar", IsChecked = _s.StudioIntroOn, Foreground = Brush("TextBrush") };
        intro.Click += (_, _) => _s.StudioIntroOn = intro.IsChecked == true;
        introPanel.Children.Add(intro);
        int[] introStart = { 1, 3, 5 };
        int[] introShow = { 5, 8, 12 };
        introPanel.Children.Add(Field("Aparece depois de", Chips(introStart.Select(v => v + " s").ToList(), Math.Max(0, Array.IndexOf(introStart, _s.StudioIntroStart)), i => _s.StudioIntroStart = introStart[i]), 140));
        introPanel.Children.Add(Field("Fica na tela por", Chips(introShow.Select(v => v + " s").ToList(), Math.Max(0, Array.IndexOf(introShow, _s.StudioIntroSeconds)), i => _s.StudioIntroSeconds = introShow[i]), 140));
        introPanel.Children.Add(_introPreview);

        // ---- faixa do apresentador
        var lowerPanel = new StackPanel();
        var lower = new CheckBox { Content = "Mostrar a faixa com o nome do apresentador e do canal", IsChecked = _s.StudioLowerOn, Foreground = Brush("TextBrush") };
        lower.Click += (_, _) => _s.StudioLowerOn = lower.IsChecked == true;
        lowerPanel.Children.Add(lower);
        int[] lowerStart = { 5, 15, 30, 60 };
        int[] lowerEvery = { 0, 5, 10, 20 };
        int[] lowerShow = { 6, 8, 12 };
        lowerPanel.Children.Add(Field("Primeira vez", Chips(lowerStart.Select(v => $"{v} s").ToList(), Math.Max(0, Array.IndexOf(lowerStart, _s.StudioLowerStart)), i => _s.StudioLowerStart = lowerStart[i]), 140));
        lowerPanel.Children.Add(Field("Repetir", Chips(lowerEvery.Select(v => v == 0 ? "Só uma vez" : $"a cada {v} min").ToList(), Math.Max(0, Array.IndexOf(lowerEvery, _s.StudioLowerEveryMinutes)), i => _s.StudioLowerEveryMinutes = lowerEvery[i]), 140));
        lowerPanel.Children.Add(Field("Fica na tela por", Chips(lowerShow.Select(v => v + " s").ToList(), Math.Max(0, Array.IndexOf(lowerShow, _s.StudioLowerSeconds)), i => _s.StudioLowerSeconds = lowerShow[i]), 140));
        lowerPanel.Children.Add(Field("Canto", Chips(CornerNames, Math.Clamp(_s.StudioLowerCorner, 0, 3), i => _s.StudioLowerCorner = i), 140));
        lowerPanel.Children.Add(_lowerPreview);

        // ---- marca d'água
        var logoPanel = new StackPanel();
        var logo = new CheckBox { Content = "Deixar o logo sempre num canto do vídeo", IsChecked = _s.StudioLogoOn, Foreground = Brush("TextBrush") };
        logo.Click += (_, _) => _s.StudioLogoOn = logo.IsChecked == true;
        logoPanel.Children.Add(logo);
        logoPanel.Children.Add(LogoEditor());
        logoPanel.Children.Add(_logoPreview);
        logoPanel.Children.Add(Muted("Aparece na live, na gravação e no replay. Mudou tamanho, transparência ou posição com a live no ar? Entra na hora, sem reiniciar.", 11));

        foreach (var panel in new[] { introPanel, lowerPanel })
            panel.Children.Add(Muted("Segue o relógio da transmissão e aparece também na gravação e no replay. Com o estúdio no ar, entra ao usar \"Aplicar agora\".", 11));

        var cards = new WrapPanel();
        cards.Children.Add(SummaryCard("Identidade", null, _s.StudioChannelName.Length > 0 ? _s.StudioChannelName : "Nome, apresentador, frase, logo e cor do canal.", identity, "Editar", BuildChannel));
        cards.Children.Add(SummaryCard("Abertura", _s.StudioIntroOn, $"Cartão de entrada, {_s.StudioIntroSeconds} s na tela.", introPanel, "Editar", BuildChannel));
        cards.Children.Add(SummaryCard("Faixa com nome", _s.StudioLowerOn, _s.StudioLowerEveryMinutes == 0 ? "Aparece uma vez, no rodapé." : $"Volta a cada {_s.StudioLowerEveryMinutes} min.", lowerPanel, "Editar", BuildChannel));
        cards.Children.Add(SummaryCard("Logo", _s.StudioLogoOn, _s.StudioChannelLogo is null ? "Sua marca num canto da tela (escolha o logo em Identidade)." : $"{CurrentLogo().WidthPx} px · muda ao vivo, sem reiniciar", logoPanel, "Editar", BuildChannel));
        _tabChannel.Children.Add(cards);
        RefreshChannelPreview();
    }

    private void ChannelChanged(object? sender, TextChangedEventArgs e)
    {
        _s.StudioChannelName = _chName.Text.Trim();
        _s.StudioPresenter = _chPresenter.Text.Trim();
        _s.StudioTagline = _chTagline.Text.Trim();
        RefreshChannelPreview();
    }

    private void RefreshChannelPreview()
    {
        try
        {
            var profile = Profile();
            _introPreview.Source = OverlayArt.RenderIntro(profile);
            _lowerPreview.Source = OverlayArt.RenderLowerThird(profile);
            _logoPreview.Source = OverlayArt.RenderLogo(profile);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
    }

    private void PickLogo()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Imagens (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp", Title = "Escolha o logo do canal" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _s.StudioChannelLogo = OverlayArt.Import(dialog.FileName, OverlayPath("channel-logo.png"));
            RefreshChannelPreview();
            SetStatus("Logo do canal guardado.", "OkBrush");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            SetStatus("Não foi possível usar essa imagem: " + ex.Message, "BadBrush");
        }
    }

    /// <summary>Desenha as camadas ligadas e devolve a lista para o FFmpeg (a escrita em disco só ao iniciar ou aplicar).</summary>
    private List<OverlayLayer> BuildLayers(bool write) => BuildLayers(write, _s.StudioIntroOn, _s.StudioLowerOn, _s.StudioLogoOn);

    /// <summary>As camadas pedidas, sempre na ordem entrada, faixa, logo.</summary>
    private List<OverlayLayer> BuildLayers(bool write, bool intro, bool lower, bool logo)
    {
        var layers = new List<OverlayLayer>();
        var profile = Profile();
        if (intro)
        {
            if (write) OverlayArt.SavePng(OverlayArt.RenderIntro(profile), OverlayPath("intro.png"));
            layers.Add(new OverlayLayer(OverlayKind.Intro, OverlayPath("intro.png"), CameraCorner.TopLeft, 46, _s.StudioIntroStart, 0, _s.StudioIntroSeconds));
        }
        if (lower)
        {
            if (write) OverlayArt.SavePng(OverlayArt.RenderLowerThird(profile), OverlayPath("lower.png"));
            layers.Add(new OverlayLayer(OverlayKind.LowerThird, OverlayPath("lower.png"), (CameraCorner)Math.Clamp(_s.StudioLowerCorner, 0, 3), 38, _s.StudioLowerStart, _s.StudioLowerEveryMinutes, _s.StudioLowerSeconds));
        }
        if (logo)
        {
            if (write) OverlayArt.SavePng(OverlayArt.RenderLogo(profile), OverlayPath("logo.png"));
            layers.Add(new OverlayLayer(OverlayKind.Logo, OverlayPath("logo.png"), (CameraCorner)Math.Clamp(_s.StudioLogoCorner, 0, 3), _s.StudioLogoPercent, 0, 0, 0));
        }
        return layers;
    }

    private string LayersKey()
    {
        long logoSize = _s.StudioChannelLogo is { } l && File.Exists(l) ? new FileInfo(l).Length : 0;
        return string.Join("|", _s.StudioChannelName, _s.StudioPresenter, _s.StudioTagline, _s.StudioChannelTheme, logoSize);
    }

    // ---------------------------------------------------------------- Pix

    private static readonly int[] PixPercents = { 10, 14, 18, 22 };
    private static readonly int[] PixEvery = { 0, 3, 5, 10 };
    private static readonly int[] PixSeconds = { 10, 20, 30 };

    private void BuildPix()
    {
        _tabPix.Children.Clear();
        foreach (var box in new FrameworkElement[] { _pixStatus, _pixPreview, _pixOwnPreview }) Detach(box);

        var on = Check("Mostrar o QR do Pix na transmissão", "O QR aparece num canto do vídeo (na transmissão, na gravação e no replay) para o público apoiar a live.");
        on.IsChecked = _s.StudioPixOn;
        on.Click += (_, _) => { _s.StudioPixOn = on.IsChecked == true; UpdateGhosts(); BuildPixCard(); };
        _tabPix.Children.Add(on);

        _tabPix.Children.Add(Field("Origem do QR", Chips(new[] { "Gerar pela minha chave Pix", "Usar o QR do meu banco" }, _s.StudioPixUseOwn ? 1 : 0, i => { _s.StudioPixUseOwn = i == 1; BuildPix(); }), 130));
        if (_s.StudioPixUseOwn)
        {
            var pickOwn = SmallButton("Escolher a imagem do QR...", (_, _) => PickPixImage());
            pickOwn.Margin = new Thickness(0, 0, 8, 4);
            _tabPix.Children.Add(Field("Imagem", pickOwn, 130));
            _pixNote.Text = _s.StudioPixNote;
            Detach(_pixNote);
            _pixNote.TextChanged -= PixChanged;
            _pixNote.TextChanged += PixChanged;
            _tabPix.Children.Add(Field("Legenda", _pixNote, 130));
            _tabPix.Children.Add(Muted("Use o QR que o seu banco gera (do aplicativo, o do Pix \"Receber\" ou o de cobrança fixa). O programa só coloca uma moldura com o nome do canal e a legenda; ele não altera nem lê o QR, e quem paga confere o nome do recebedor no banco. Escolha um QR que não expira (o dinâmico deixa de valer).", 11));
            AddPixPositionFields();
            RefreshPix();
            BuildPixCard();
            return;
        }

        _pixKey.Text = _s.StudioPixKey;
        _pixName.Text = _s.StudioPixName;
        _pixCity.Text = _s.StudioPixCity;
        _pixAmount.Text = _s.StudioPixAmount > 0 ? _s.StudioPixAmount.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture) : "";
        _pixNote.Text = _s.StudioPixNote;
        foreach (var box in new[] { _pixKey, _pixName, _pixCity, _pixAmount, _pixNote }) { Detach(box); box.TextChanged -= PixChanged; box.TextChanged += PixChanged; }

        _tabPix.Children.Add(Field("Chave Pix", _pixKey, 130));
        _tabPix.Children.Add(Field("Nome de quem recebe", _pixName, 130));
        _tabPix.Children.Add(Field("Cidade", _pixCity, 130));
        _tabPix.Children.Add(Field("Valor (R$, opcional)", _pixAmount, 130));
        _tabPix.Children.Add(Field("Mensagem", _pixNote, 130));
        AddPixPositionFields();

        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
        var copy = SmallButton("Copiar \"Pix copia e cola\"", (_, _) =>
        {
            if (_pixPayload is null) { SetStatus("Preencha a chave, o nome e a cidade primeiro.", "WarnBrush"); return; }
            if (TryCopy(_pixPayload)) SetStatus("Código Pix copiado. Cole no chat ou na descrição da live.", "OkBrush");
        });
        copy.Margin = new Thickness(0, 0, 8, 4);
        actions.Children.Add(copy);
        var save = SmallButton("Salvar imagem do QR...", (_, _) => SavePixImage());
        save.Margin = new Thickness(0, 0, 8, 4);
        actions.Children.Add(save);
        _tabPix.Children.Add(actions);

        _pixStatus.Margin = new Thickness(0, 2, 0, 4);
        _tabPix.Children.Add(_pixStatus);
        _tabPix.Children.Add(_pixPreview);
        BuildPixCard();
        _tabPix.Children.Add(Muted("Este é o Pix estático: o dinheiro cai direto na sua conta, sem intermediário e sem taxa do MB Extreme. Em compensação o programa NÃO fica sabendo quando alguém paga (o banco é quem avisa), então não há alerta automático na tela com o nome e o valor do apoiador. Esse alerta, como nos serviços de \"live pix\", exige um provedor de pagamentos que confirme cada Pix e um servidor para avisar a transmissão; está descrito em docs/ESTUDIO-GRAVACAO-TRANSMISSAO.md.", 11));
        RefreshPix();
    }

    private void AddPixPositionFields()
    {
        _tabPix.Children.Add(Field("Posição", Chips(CornerNames, Math.Clamp(_s.StudioPixCorner, 0, 3), i => { _s.StudioPixCorner = i; UpdateGhosts(); }), 130));
        _tabPix.Children.Add(Field("Tamanho", Chips(PixPercents.Select(p => p + "%").ToList(), Math.Max(0, Array.IndexOf(PixPercents, _s.StudioPixPercent)), i => { _s.StudioPixPercent = PixPercents[i]; UpdateGhosts(); }), 130));
        _tabPix.Children.Add(Field("Aparecer", Chips(PixEvery.Select(m => m == 0 ? "Sempre" : $"a cada {m} min").ToList(), Math.Max(0, Array.IndexOf(PixEvery, _s.StudioPixEveryMinutes)), i => _s.StudioPixEveryMinutes = PixEvery[i]), 130));
        _tabPix.Children.Add(Field("Por quanto tempo", Chips(PixSeconds.Select(m => m + " s").ToList(), Math.Max(0, Array.IndexOf(PixSeconds, _s.StudioPixShowSeconds)), i => _s.StudioPixShowSeconds = PixSeconds[i]), 130));
    }

    private void PickPixImage()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Imagens (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp", Title = "Escolha a imagem do QR do seu banco" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _s.StudioPixOwnImage = OverlayArt.Import(dialog.FileName, OverlayPath("pix-banco.png"));
            RefreshPix();
            SetStatus("QR do banco guardado.", "OkBrush");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            SetStatus("Não foi possível usar essa imagem: " + ex.Message, "BadBrush");
        }
    }

    private void PixChanged(object? sender, TextChangedEventArgs e) => RefreshPix();

    private void RefreshPix()
    {
        if (_s.StudioPixUseOwn)
        {
            _s.StudioPixNote = _pixNote.Text.Trim();
            try
            {
                if (_s.StudioPixOwnImage is { } own && File.Exists(own))
                {
                    _pixOwnPreview.Source = OverlayArt.RenderPixOwn(own, _s.StudioChannelName, _s.StudioPixNote);
                    Detach(_pixOwnPreview);
                    if (!_tabPix.Children.Contains(_pixOwnPreview)) _tabPix.Children.Add(_pixOwnPreview);
                    _pixOwnPreview.Visibility = Visibility.Visible;
                    _pixPayload = null;
                    return;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException) { }

            _pixOwnPreview.Visibility = Visibility.Collapsed;
            return;
        }

        _s.StudioPixKey = _pixKey.Text.Trim();
        _s.StudioPixName = _pixName.Text.Trim();
        _s.StudioPixCity = _pixCity.Text.Trim();
        _s.StudioPixNote = _pixNote.Text.Trim();
        string amountText = _pixAmount.Text.Trim().Replace(',', '.');
        decimal amount = 0;
        bool amountOk = amountText.Length == 0 || decimal.TryParse(amountText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out amount);
        _s.StudioPixAmount = amountOk ? amount : 0;

        try
        {
            if (!amountOk) throw new ArgumentException("Valor inválido. Use números, como 10,00.");
            if (_s.StudioPixKey.Length == 0) throw new ArgumentException("Digite a chave Pix para gerar o QR.");
            _pixPayload = PixPayload.Build(_s.StudioPixKey, _s.StudioPixName, _s.StudioPixCity, amount > 0 ? amount : null, _s.StudioPixNote);
            _pixPreview.Source = PixImage.Render(_pixPayload, string.IsNullOrWhiteSpace(_s.StudioPixNote) ? "Apoie via Pix" : _s.StudioPixNote, PixPayload.Clean(_s.StudioPixName, 25));
            _pixPreview.Visibility = Visibility.Visible;
            _pixStatus.Text = "✓ QR gerado" + (amount > 0 ? $" para R$ {amount:0.00}" : " (quem paga escolhe o valor)") + ". Confira o recebedor no aplicativo do banco ao testar.";
            _pixStatus.Foreground = Brush("OkBrush");
        }
        catch (ArgumentException ex)
        {
            _pixPayload = null;
            _pixPreview.Source = null;
            _pixPreview.Visibility = Visibility.Collapsed;
            _pixStatus.Text = _s.StudioPixKey.Length == 0 ? ex.Message : "⚠ " + ex.Message;
            _pixStatus.Foreground = Brush(_s.StudioPixKey.Length == 0 ? "MutedBrush" : "WarnBrush");
        }
    }

    private void SavePixImage()
    {
        if (_pixPayload is null || _pixPreview.Source is not System.Windows.Media.Imaging.BitmapSource image) { SetStatus("Preencha a chave, o nome e a cidade primeiro.", "WarnBrush"); return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Imagem PNG (*.png)|*.png", FileName = "pix-qr.png", Title = "Salvar o QR do Pix" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            PixImage.SavePng(image, dialog.FileName);
            SetStatus("QR salvo em " + dialog.FileName, "OkBrush");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus("Não foi possível salvar: " + ex.Message, "BadBrush");
        }
    }

    private static readonly StreamService[] ServiceOrder = { StreamService.Twitch, StreamService.YouTube, StreamService.Facebook, StreamService.Custom };

    private StreamService CurrentService() => (StreamService)Math.Clamp(_s.StudioStreamService, 0, 3);

    private const string KickUrl = "rtmps://fa723fc1b171.global-contribute.live-video.net/app";

    /// <summary>
    /// Plataformas em cartões (como na maquete da Live): YouTube, Twitch, Kick, TikTok, Facebook, Instagram e servidor próprio.
    /// Kick usa o servidor próprio com o endereço da Kick; TikTok e Instagram vão na vertical.
    /// </summary>
    private System.Windows.Controls.Primitives.UniformGrid PlatformGrid(StreamService service)
    {
        string main = MainCard();
        var marked = _s.StudioExtraStreams.Select(e => e.Card).Append(main).ToHashSet();
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (key, title, detail, color) in new[]
        {
            ("youtube", "YouTube", "horizontal", "#FF0000"), ("twitch", "Twitch", "horizontal", "#9146FF"), ("kick", "Kick", "horizontal", "#53FC18"),
            ("instagram", "Instagram", "vertical", "#E1306C"), ("tiktok", "TikTok", "vertical", "#111111"), ("facebook", "Facebook", "horizontal", "#1877F2"),
            ("custom", "Outro servidor", "qualquer RTMP", "#555555"),
        })
        {
            var box = new CheckBox { IsChecked = marked.Contains(key) };
            var icon = new Border
            {
                CornerRadius = new CornerRadius(6), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
                Child = new TextBlock { Text = title[..1], FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var tag = key == main ? MBExtreme.UI.Controls.CompactPick.Tag("Principal", "OkBrush") : null;
            var card = MBExtreme.UI.Controls.CompactPick.Card(box, icon, title, detail, tag);
            string k = key;
            box.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() => TogglePlatform(k)));
            grid.Children.Add(card);
        }
        return grid;
    }

    private void ChoosePlatform(string key)
    {
        switch (key)
        {
            case "instagram": ChooseVerticalPlatform(1); return;
            case "tiktok": ChooseVerticalPlatform(2); return;
        }
        _s.StudioStreamPreset = 0;
        var service = key switch { "youtube" => StreamService.YouTube, "twitch" => StreamService.Twitch, "facebook" => StreamService.Facebook, _ => StreamService.Custom };
        _s.StudioStreamService = (int)service;
        if (key == "kick") _s.StudioCustomUrl = KickUrl;
        else if (key == "custom" && _s.StudioCustomUrl.Contains("live-video.net", StringComparison.OrdinalIgnoreCase)) _s.StudioCustomUrl = "rtmp://";
        // o limite de banda escolhido pode ser maior que o máximo da nova plataforma
        int max = PlatformSpecs.For(service).MaxVideoKbps / 1000;
        if (_s.StudioStreamCapMbps > max) _s.StudioStreamCapMbps = 0;
        BuildStream();
    }

    private void BuildStream()
    {
        foreach (var element in new FrameworkElement[] { _specText, _netNow, _planText, _uploadResult, _chatId, _customUrl })
            Detach(element);
        _tabStream.Children.Clear();
        var service = CurrentService();
        _tabStream.Children.Add(Field("Plataformas", PlatformGrid(service)));
        _tabStream.Children.Add(Muted("Marque uma ou mais: duas marcadas = a live vai para as duas ao mesmo tempo (o vídeo é codificado uma vez só).", 11));
        _tabStream.Children.Add(KeyBlocks());
        _tabStream.Children.Add(ModeCards(live: true));
        // live com 2 PCs: atalho visível aqui na Live (o mesmo de Overlays › Chat e extras)
        var linkRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        linkRow.Children.Add(SmallButton(_linkHost is null ? "Live com 2 PCs: enviar este PC para outro (MB Link)" : "MB Link ligado: ver o envio", (_, _) => OpenLinkSender()));
        linkRow.Children.Add(new TextBlock { Text = "  No PC da live: Cenas › + Adicionar fonte › PC na rede.", FontSize = 11.5, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        _tabStream.Children.Add(linkRow);
        int keepStream = _tabStream.Children.Count;

        _tabStream.Children.Add(BuildVerticalLiveCard());

        // padrões da plataforma
        _specText.Foreground = Brush("TextBrush");
        _tabStream.Children.Add(CardOf(_specText));

        // limite de banda
        var spec = PlatformSpecs.For(service);
        var caps = CapOptions.Where(c => c == 0 || c * 1000 <= spec.MaxVideoKbps).ToList();
        _tabStream.Children.Add(Field("Limite de banda", Chips(caps.Select(c => c == 0 ? "Padrão da plataforma" : c + " Mbps").ToList(),
            Math.Max(0, caps.IndexOf(_s.StudioStreamCapMbps)), i => { _s.StudioStreamCapMbps = caps[i]; UpdatePlan(); })));
        var measure = new WrapPanel();
        var measureButton = SmallButton("Medir meu envio de internet", async (_, _) => await MeasureUploadAsync());
        measureButton.Margin = new Thickness(0, 0, 8, 4);
        measure.Children.Add(measureButton);
        var useFit = SmallButton("Usar a taxa sugerida", (_, _) =>
        {
            if (_fitMbps <= 0) return;
            _s.StudioStreamCapMbps = Math.Min(_fitMbps, spec.MaxVideoKbps / 1000);
            BuildStream();
        });
        useFit.Margin = new Thickness(0, 0, 8, 4);
        useFit.Visibility = Vis(_fitMbps > 0);
        measure.Children.Add(useFit);
        _tabStream.Children.Add(Field("", measure));
        _uploadResult.Foreground = Brush("MutedBrush");
        _tabStream.Children.Add(Field("", _uploadResult));

        // uso da internet e plano
        _netNow.Foreground = Brush("MutedBrush");
        _netNow.FontSize = 12;
        _tabStream.Children.Add(Field("Internet agora", _netNow));
        _planText.FontSize = 12;
        _tabStream.Children.Add(Field("Vai transmitir", _planText));

        // destino e chave
        _customUrl.Text = _s.StudioCustomUrl;
        _customUrl.Visibility = Vis(service == StreamService.Custom);
        _tabStream.Children.Add(_customUrl);
        _customUrl.ToolTip = "Endereço do servidor (Kick e outras plataformas informam). A chave fica em Live › Contas e chaves.";

        // chat
        var chatRow = new WrapPanel();
        _syncingId = true;
        _chatId.Text = _s.StudioChatId;
        _syncingId = false;
        _chatId.TextChanged -= ChatIdChanged;
        _chatId.TextChanged += ChatIdChanged;
        _chatId.Margin = new Thickness(0, 0, 8, 4);
        chatRow.Children.Add(_chatId);
        var openChat = SmallButton("Abrir o chat", (_, _) => OpenChat());
        openChat.Margin = new Thickness(0, 0, 0, 4);
        chatRow.Children.Add(openChat);
        _tabStream.Children.Add(Field(Muted("Chat da transmissão", 12), chatRow));
        _chatId.ToolTip = ChatLinks.Supports(service)
            ? ChatLinks.Prompt(service) + ". O chat abre numa janela própria, que você pode deixar ao lado do jogo ou em outro monitor."
            : ChatLinks.Prompt(service) + ".";
        FoldDetails(_tabStream, keepStream, live: true);
        UpdatePlan();
        if (_tabAccounts.Children.Count > 0) BuildAccounts();   // o nome da plataforma aparece na chave
    }

    private void ChatIdChanged(object? sender, TextChangedEventArgs e)
    {
        if (_syncingId) return;
        _syncingId = true;
        _statsId.Text = _chatId.Text;
        _s.StudioChatId = _chatId.Text.Trim();
        _syncingId = false;
    }

    /// <summary>Atualiza o cartão "padrões da plataforma" e o resumo do que será enviado, com as configurações atuais.</summary>
    private void UpdatePlan()
    {
        var service = CurrentService();
        var spec = PlatformSpecs.For(service);
        int height = CurrentVertical()?.Width ?? StudioCommand.FitOutput(CurrentArea().Width, CurrentArea().Height, Resolutions[Math.Clamp(_s.StudioResolution, 0, Resolutions.Length - 1)].Height).Height;
        var plan = StreamPlan.Build(service, height, _s.StudioFps, _s.StudioBitrateMbps, _s.StudioStreamCapMbps, _s.StudioAudioKbps);
        var range = PlatformSpecs.BitrateRange(plan.Height, plan.Fps);

        _specText.Text =
            $"Padrão da {spec.Name}: até {spec.MaxHeight}p a {spec.MaxFps} fps · taxa de vídeo até {spec.MaxVideoKbps / 1000.0:0.#} Mbps · quadro-chave a cada {spec.KeyframeSeconds} s\n" +
            $"{spec.Video} · áudio {spec.RecommendedAudioKbps} kbps (máx. {spec.MaxAudioKbps})\n" +
            $"Para {plan.Height}p a {plan.Fps} fps, o recomendado é {range.Min / 1000.0:0.#} a {range.Max / 1000.0:0.#} Mbps.\n" +
            spec.Note;

        var text = new System.Text.StringBuilder();
        text.Append($"{plan.Height}p · {plan.Fps} fps · vídeo {plan.VideoMbps:0.#} Mbps + áudio {plan.AudioKbps} kbps. ");
        text.Append($"Precisa de pelo menos {plan.RequiredUploadKbps / 1000.0:0.#} Mbps de envio livre na internet.");
        foreach (string note in plan.Notes) text.Append('\n').Append("• ").Append(note);
        _planText.Text = text.ToString();
        _planText.Foreground = Brush(plan.Notes.Count > 0 ? "WarnBrush" : "TextBrush");
    }

    private async Task MeasureUploadAsync()
    {
        if (_uploadBusy) return;
        _uploadBusy = true;
        _uploadResult.Text = "Medindo o envio por alguns segundos (usa a internet, não feche)...";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            double? mbps = await UploadTest.RunAsync(http, 6, CancellationToken.None);
            if (mbps is null)
            {
                _uploadResult.Text = "Não foi possível medir (sem internet ou o teste público não respondeu). Tente de novo mais tarde.";
                return;
            }

            _fitMbps = StreamPlan.FitToUpload(mbps.Value, _s.StudioAudioKbps);
            _uploadResult.Text = $"Seu envio: {mbps.Value:0.#} Mbps. Taxa sugerida para não travar o jogo nem a rede da casa: até {_fitMbps} Mbps (70% do envio, menos o áudio).";
            BuildStream();
        }
        finally
        {
            _uploadBusy = false;
        }
    }

    private void OpenChat()
    {
        var service = CurrentService();
        string? url = ChatLinks.Url(service, _chatId.Text);
        if (url is null)
        {
            SetStatus(ChatLinks.Supports(service) ? ChatLinks.Prompt(service) + " (confira o que digitou)." : ChatLinks.Prompt(service) + ".", "WarnBrush");
            return;
        }

        _s.StudioChatId = _chatId.Text.Trim();
        _s.Save();
        try
        {
            // janela de aplicativo do Edge (sem abas nem barra de endereço), do tamanho de um chat
            Process.Start(new ProcessStartInfo("msedge.exe") { UseShellExecute = true, Arguments = $"--app=\"{url}\" --window-size=400,640" });
        }
        catch (Win32Exception)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Win32Exception ex) { SetStatus("Não foi possível abrir o chat: " + ex.Message, "BadBrush"); }
        }
    }

    private void BuildReplaySettings()
    {
        Detach(_replayGallery);
        _tabReplay.Children.Add(_replayGallery);
        BuildReplayGallery();
        _tabReplay.Children.Add(Field("Quanto tempo guardar", Chips(ReplayOptions.Select(r => r < 60 ? r + " s" : r / 60 + " min").ToList(),
            Math.Max(0, Array.IndexOf(ReplayOptions, _s.StudioReplaySeconds)), i => _s.StudioReplaySeconds = ReplayOptions[i])));
        var beep = new CheckBox { Content = "Tocar um aviso sonoro quando o clipe for salvo", IsChecked = _s.StudioReplayBeep, Foreground = Brush("TextBrush") };
        beep.Click += (_, _) => _s.StudioReplayBeep = beep.IsChecked == true;
        _tabReplay.Children.Add(Field("Aviso", beep));
        _tabReplay.Children.Add(Muted("O replay fica só no disco enquanto o estúdio está ligado: os pedaços são apagados quando você para. Quanto maior o tempo, mais espaço em disco.", 11));

        var auto = Check("Salvar os lances automaticamente (pelo som do jogo)", "Quando a torcida e a narração sobem de repente (gol, jogada decisiva), o clipe é salvo sozinho, sem apertar nada.");
        auto.IsChecked = _s.StudioAutoClip;
        auto.Margin = new Thickness(0, 12, 0, 4);
        auto.Click += (_, _) => { _s.StudioAutoClip = auto.IsChecked == true; UpdateAutoClipText(); };
        _tabReplay.Children.Add(auto);
        _tabReplay.Children.Add(Field("Sensibilidade", Chips(new[] { "Baixa (só lances muito fortes)", "Média", "Alta (pega mais, erra mais)" }, Math.Clamp(_s.StudioAutoClipSensitivity, 0, 2), i => { _s.StudioAutoClipSensitivity = i; UpdateAutoClipText(); })));
        int[] afters = { 3, 6, 10 };
        _tabReplay.Children.Add(Field("Salvar depois do lance", Chips(afters.Select(a => a + " s").ToList(), Math.Max(0, Array.IndexOf(afters, _s.StudioAutoClipAfterSeconds)), i => _s.StudioAutoClipAfterSeconds = afters[i])));
        var toast = new CheckBox { Content = "Mostrar um aviso por cima do jogo quando um clipe for salvo", IsChecked = _s.StudioClipToast, Foreground = Brush("TextBrush") };
        toast.Click += (_, _) => _s.StudioClipToast = toast.IsChecked == true;
        _tabReplay.Children.Add(Field("Aviso na tela", toast));
        Detach(_autoClipState);
        _autoClipState.Foreground = Brush("MutedBrush");
        _tabReplay.Children.Add(_autoClipState);
        _tabReplay.Children.Add(Muted("Como funciona: o programa compara o volume do jogo agora com o volume normal da partida. É uma estimativa pelo SOM, não uma leitura do que acontece na tela: pode salvar um momento barulhento que não era gol e deixar passar um lance silencioso. Para não perder nada, o atalho de salvar replay continua valendo. O clipe tem o tamanho do tempo guardado acima e esta opção vale na hora, mesmo com a transmissão no ar. Precisa do Replay ligado e do som do PC ativo; o seu microfone não conta.", 11));
        UpdateAutoClipText();
    }

    private void UpdateAutoClipText()
    {
        string[] levels = { "baixa", "média", "alta" };
        _autoClipState.Text = !_s.StudioAutoClip
            ? "Lances automáticos: desligados."
            : $"Lances automáticos: ligados (sensibilidade {levels[Math.Clamp(_s.StudioAutoClipSensitivity, 0, 2)]})." + (_outReplay ? "" : " Ligue o bloco Replay instantâneo para valer.");
    }

    private void BuildShortcuts()
    {
        _tabShortcuts.Children.Add(Muted("Funcionam com o jogo em tela cheia e com o MB Extreme minimizado. Usam Ctrl + Shift ou Ctrl + Alt com F5 a F12, combinações que o Windows e quase todos os jogos não usam.", 11));
        var actions = new[]
        {
            (StudioAction.SaveReplay, "Salva os últimos segundos como um clipe (precisa do Replay ligado)."),
            (StudioAction.ToggleRecord, "Liga a gravação com a última origem usada; aperte de novo para parar."),
            (StudioAction.ToggleStream, "Liga a transmissão com o último destino usado; aperte de novo para parar."),
        };
        foreach (var (action, help) in actions)
        {
            var act = action;
            var current = HotkeyBinding.Parse(Stored(act));
            int modIndex = current?.Modifier == HotkeyModifier.CtrlAlt ? 1 : 0;
            var keys = new List<string> { "Desligado" };
            for (int f = HotkeyBinding.MinKey; f <= HotkeyBinding.MaxKey; f++) keys.Add("F" + f);
            int keyIndex = current is null ? 0 : current.FKey - HotkeyBinding.MinKey + 1;

            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = StudioHotkeys.Title(act), FontWeight = FontWeights.SemiBold, FontSize = 13 });
            panel.Children.Add(Muted(help, 11));
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            int mod = modIndex, key = keyIndex;
            void Apply()
            {
                string value = key == 0 ? "" : new HotkeyBinding(mod == 1 ? HotkeyModifier.CtrlAlt : HotkeyModifier.CtrlShift, HotkeyBinding.MinKey + key - 1).Stored;
                Store(act, value);
                _s.Save();
                _studio.ApplyHotkeys(_s);
                ShowHotkeyNote();
            }
            row.Children.Add(Chips(new[] { "Ctrl + Shift", "Ctrl + Alt" }, mod, i => { mod = i; Apply(); }));
            row.Children.Add(new Border { Width = 14 });
            row.Children.Add(Chips(keys, key, i => { key = i; Apply(); }));
            panel.Children.Add(row);
            var card = CardOf(panel);
            card.Padding = new Thickness(12, 8, 12, 4);
            card.Margin = new Thickness(0, 0, 0, 6);
            _tabShortcuts.Children.Add(card);
        }

        _tabShortcuts.Children.Add(_hotkeyNote);
        ShowHotkeyNote();
    }

    private string Stored(StudioAction action) => action switch
    {
        StudioAction.SaveReplay => _s.StudioHotkeySave,
        StudioAction.ToggleRecord => _s.StudioHotkeyRecord,
        _ => _s.StudioHotkeyStream,
    };

    private void Store(StudioAction action, string value)
    {
        switch (action)
        {
            case StudioAction.SaveReplay: _s.StudioHotkeySave = value; break;
            case StudioAction.ToggleRecord: _s.StudioHotkeyRecord = value; break;
            default: _s.StudioHotkeyStream = value; break;
        }
    }

    private void ShowHotkeyNote()
    {
        var failures = _studio.HotkeyFailures;
        _hotkeyNote.FontSize = 12;
        if (failures.Count == 0)
        {
            _hotkeyNote.Text = "Atalhos ativos.";
            _hotkeyNote.Foreground = Brush("OkBrush");
            return;
        }

        _hotkeyNote.Text = "Não foi possível ativar: " + string.Join("; ", failures) + ". Escolha outra combinação.";
        _hotkeyNote.Foreground = Brush("WarnBrush");
    }

    private void BuildCompat()
    {
        _tabAdvanced.Children.Add(Heading("Modo compatível (sem FFmpeg)"));
        _tabAdvanced.Children.Add(Muted("Grava a tela inteira em AVI sem instalar nada e sem áudio. Mais pesado e limitado; use só se o modo principal não funcionar no seu PC.", 11));
        _tabAdvanced.Children.Add(Field("Quadros", Chips(AviRates.Select(r => r + " fps").ToList(), _aviRate, i => _aviRate = i)));
        _tabAdvanced.Children.Add(Field("Tamanho", Chips(AviScales.Select(s => $"{s:0%}").ToList(), _aviScale, i => _aviScale = i)));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var aviStart = SmallButton("Gravar em modo compatível", (_, _) => ToggleAvi(), false);
        aviStart.Margin = new Thickness(0);
        row.Children.Add(aviStart);
        _tabAdvanced.Children.Add(row);
    }

    // ---------------------------------------------------------------- inicialização e dados

    private static Visibility Vis(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private static int NearestVolume(double v)
    {
        int best = 0;
        for (int i = 1; i < Volumes.Length; i++)
            if (Math.Abs(Volumes[i].Value - v) < Math.Abs(Volumes[best].Value - v)) best = i;
        return best;
    }

    private async Task InitAsync()
    {
        try
        {
            var hw = await AppServices.Hardware();
            int tier = MBExtreme.Core.Games.GameAdvisor.Tier(hw);
            if (tier != _tier) { _tier = tier; BuildVideo(); }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Management.ManagementException or AggregateException) { }
        _ffmpegPath = await Task.Run(FfmpegRecorder.Locate);
        if (_ffmpegPath is null)
        {
            // o motor de vídeo vem com o programa; se sumiu, baixa sozinho (sem instalar nada no Windows)
            await InstallFfmpegAsync();
        }
        RebuildCameras();
        if (_ffmpegPath is null) return;

        if (_encoders.Count == 0 && AppServices.CachedEncoders is { Count: > 0 } cached) _encoders = cached;
        if (_encoders.Count == 0 && _s.StudioEncoderCache.Count > 0 && _s.StudioEncoderStamp == EngineStamp(_ffmpegPath))
            _encoders = AppServices.CachedEncoders = FfmpegCommand.FromNames(_s.StudioEncoderCache);
        if (_encoders.Count > 0) BuildEncoderChoice();
        else await DetectAsync();   // primeira vez (ou motor novo): testa a placa sozinho
    }

    private static string EngineStamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return FfmpegCommand.Stamp(path, info.Length, info.LastWriteTimeUtc) + "|teste2";   // "teste2": a lista passou a incluir o codificador do Windows
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return path; }
    }

    private static readonly System.Net.Http.HttpClient EngineHttp = new() { Timeout = TimeSpan.FromMinutes(10) };

    /// <summary>Baixa o motor de vídeo oficial (só quando ele não veio junto com o programa), confere e guarda na pasta do MB Extreme.</summary>
    private async Task InstallFfmpegAsync()
    {
        if (_engineDownloading) return;
        _engineDownloading = true;
        try
        {
            _engineStatus.Text = "Preparando o motor de vídeo (só desta vez)...";
            var progress = new Progress<double>(p => _engineStatus.Text = $"Baixando o motor de vídeo (só desta vez)... {p:0}%");
            var (path, message) = await FfmpegProvision.DownloadAsync(EngineHttp, progress, CancellationToken.None);
            _engineStatus.Text = message;
            if (path is null) { SetStatus(message, "WarnBrush"); return; }
            _ffmpegPath = path;
        }
        finally { _engineDownloading = false; }
    }

    private bool _engineDownloading;

    protected override async void OnProgressClosed()
    {
        RefreshFiles();
        await InitAsync();
    }

    private async Task DetectAsync()
    {
        _ffmpegPath ??= await Task.Run(FfmpegRecorder.Locate);
        if (_ffmpegPath is null)
        {
            await InstallFfmpegAsync();
            if (_ffmpegPath is null) return;
        }

        SetStatus("Testando os codificadores da sua placa de vídeo (alguns segundos)...");
        _engineStatus.Text = "Testando os codificadores da sua placa de vídeo...";
        string path = _ffmpegPath;
        var results = await Task.Run(() => FfmpegRecorder.ProbeEncodersDetailed(path));
        _encoderProblems = results.Where(r => !r.Works).ToList();
        _encoders = results.Where(r => r.Works).Select(r => r.Option).ToList();
        AppServices.CachedEncoders = _encoders;
        _s.StudioEncoderCache = _encoders.Select(e => e.FfmpegName).ToList();
        _s.StudioEncoderStamp = EngineStamp(path);
        _s.Save();
        bool gpu = _encoders.Any(e => e.Kind is not (EncoderKind.Software or EncoderKind.MediaFoundation));
        SetStatus(EncoderDiagnosis.Summary(results), gpu ? "OkBrush" : "WarnBrush");
        BuildEncoderChoice();
    }

    /// <summary>Codificadores que falharam no último teste, com o motivo (some quando o programa usa a lista guardada).</summary>
    private IReadOnlyList<EncoderTestResult> _encoderProblems = Array.Empty<EncoderTestResult>();

    private void BuildEncoderChoice()
    {
        _qualityEncoder.Children.Clear();
        if (_encoders.Count == 0)
        {
            _qualityEncoder.Children.Add(Muted("Testando a placa de vídeo...", 11.5));
            return;
        }
        _engineStatus.Text = "Pronto: motor de vídeo e codificadores da placa encontrados.";
        int saved = _encoders.ToList().FindIndex(e => e.FfmpegName == _s.StudioEncoderName);
        int best = Math.Max(0, EncoderChoice.BestIndex(_encoders));
        if (!_s.StudioEncoderBestChosen)
        {
            // uma vez só: passa para o melhor da placa (AV1 nas RTX 40/50 e RX 7000+); depois vale o que a pessoa escolher
            saved = best;
            _s.StudioEncoderName = _encoders[best].FfmpegName;
            _s.StudioEncoderBestChosen = true;
            _s.Save();
        }
        _encoderIndex = saved >= 0 ? saved : best;
        _qualityEncoder.Children.Add(Chips(_encoders.Select(e => e.Title).ToList(), _encoderIndex, i =>
        {
            _encoderIndex = i;
            _s.StudioEncoderName = _encoders[i].FfmpegName;
            _s.Save();
            RefreshInfoLine();
        }));
        if (_encoders[_encoderIndex].Kind == EncoderKind.Software)
            _qualityEncoder.Children.Add(Muted("Atenção: o processador (x264) pesa muito no jogo. Prefira um codificador da placa de vídeo.", 11));
        else if (_encoders[_encoderIndex].Kind == EncoderKind.MediaFoundation)
            _qualityEncoder.Children.Add(Muted("Codificador do Windows: usa a placa de vídeo, mas com menos ajustes. Se o da placa voltar a funcionar (driver novo), ele passa na frente.", 11));
        // o que falhou no teste e por quê (AV1 numa placa que não tem fica de fora: o aviso de formatos que faltam já cobre)
        foreach (var problem in _encoderProblems.Where(p => p.Problem != EncoderProblem.NoHardware).OrderBy(p => p.Option.Title, StringComparer.CurrentCulture))
        {
            var line = Muted("✖  " + problem.Text, 11);
            line.Foreground = Brush(problem.Problem == EncoderProblem.OldDriver ? "WarnBrush" : "MutedBrush");
            if (problem.Detail.Length > 0) line.ToolTip = "Mensagem do motor de vídeo: " + problem.Detail;
            _qualityEncoder.Children.Add(line);
        }
        var redo = SmallButton("Testar de novo", async (_, _) => await DetectAsync());
        redo.HorizontalAlignment = HorizontalAlignment.Left;

        // codecs que a placa não tem (AV1 só existe em placas mais novas): avisa em vez de esconder
        var makers = _encoders.Select(e => e.Kind).Distinct().ToList();
        var missing = new List<string>();
        foreach (var kind in makers)
            foreach (var codec in new[] { VideoCodec.H264, VideoCodec.Hevc, VideoCodec.Av1 })
                if (!_encoders.Any(e => e.Kind == kind && e.Codec == codec))
                    missing.Add(new EncoderOption(codec, kind, "").Title);
        if (missing.Count > 0)
        {
            var note = Muted("Sem suporte nesta placa: " + string.Join(", ", missing) + ".", 11);
            _qualityEncoder.Children.Add(note);
        }
        _qualityEncoder.Children.Add(redo);
        BuildVertical();   // a gravação vertical lista os mesmos codificadores
    }

    private void RefreshDisplays()
    {
        _displayList = CaptureCatalog.Displays();
        var names = _displayList.Count > 0
            ? _displayList.Select(d => d.Title).ToList()
            : new List<string> { $"Tela principal · {ScreenInfo.Primary.Width}×{ScreenInfo.Primary.Height}" };
        _displayIndex = Math.Clamp(_displayIndex, 0, names.Count - 1);
        _displayHost.Children.Clear();
        _displayHost.Children.Add(Chips(names, _displayIndex, i => { _displayIndex = i; UpdatePlan(); RefreshCaptureButton(); }));
        RefreshCaptureButton();
    }

    private void RefreshWindows()
    {
        _windowList = CaptureCatalog.Windows();
        _windows.SetItems(_windowList.Select(w => w.DisplayName).ToList(), _windowList.Count > 0 ? 0 : -1);
        if (_windowList.Count == 0) SetStatus("Nenhuma janela encontrada. Abra o programa e atualize a lista.", "WarnBrush");
    }

    private void RefreshAudioDevices()
    {
        _outList = AudioDevices.Outputs();
        _micList = AudioDevices.Microphones();
        var outs = new List<string> { "Padrão do Windows" };
        outs.AddRange(_outList.Select(d => d.Name));
        _outputs.SetItems(outs, Math.Max(0, _outList.ToList().FindIndex(d => d.Id == _s.StudioOutputId) + 1));

        var mics = new List<string> { "Padrão do Windows" };
        mics.AddRange(_micList.Select(d => d.Name));
        _mics.SetItems(mics, Math.Max(0, _micList.ToList().FindIndex(d => d.Id == _s.StudioMicId) + 1));
    }

    // ---------------------------------------------------------------- iniciar e parar

    private async Task BeginAsync()
    {
        if (_studio.IsRunning || AppServices.Recorder.IsRecording) return;
        _rehearsing = false;
        if (_ffmpegPath is null || _encoders.Count == 0)
        {
            SetStatus("O motor de vídeo ainda está sendo preparado ou a placa ainda está sendo testada. Aguarde alguns segundos.", "WarnBrush");
            return;
        }
        if (!_outRecord && !_outStream && !_outReplay && _linkReceiver is null)
        {
            SetStatus("Marque pelo menos uma opção: gravar, transmitir ou replay.", "WarnBrush");
            return;
        }

        // a janela escolhida pode ter mudado de lugar ou fechado desde a lista
        if (_sourceTab == 1 && !await RefreshChosenWindowAsync()) return;

        var (config, error) = BuildConfig(write: true);
        if (config is null)
        {
            if (error is not null) SetStatus(error, "WarnBrush");
            return;
        }

        var target = config.Stream;
        if (target is not null)
        {
            string extra = config.VerticalStream is not null ? $" e, na vertical, no {VerticalLive.For(config.VerticalPlatform).Name}" : "";
            if (MessageBox.Show($"Começar a transmitir ao vivo para {target.DisplayName}{extra}?\n\nQuem estiver assistindo verá exatamente o que está sendo capturado.",
                    "Transmissão ao vivo", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        }

        PersistSettings(target);
        var source = config.Source;

        _start.IsEnabled = false;
        SetStatus("Iniciando...");
        try
        {
            await ReleaseCardPreviewAsync(config);
            await _studio.StartAsync(_ffmpegPath, config);
            var parts = new List<string>();
            if (_outRecord) parts.Add("gravando");
            if (_outStream) parts.Add("transmitindo para " + target!.DisplayName);
            if (_outReplay) parts.Add("replay ligado");
            SetStatus($"{char.ToUpper(parts[0][0])}{parts[0][1..]}{(parts.Count > 1 ? ", " + string.Join(", ", parts.Skip(1)) : "")} · {source.Description}", "OkBrush");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or Win32Exception)
        {
            SetStatus("Não foi possível iniciar: " + StudioCommand.MaskSecrets(ex.Message, (config.ExtraStreams ?? Array.Empty<StreamTarget>()).Cast<StreamTarget?>().Append(target).Append(config.VerticalStream).ToArray()), "BadBrush");
        }

        RefreshState();
    }

    /// <summary>Atualiza a janela escolhida (posição e título) e avisa se ela sumiu.</summary>
    private async Task<bool> RefreshChosenWindowAsync()
    {
        if (_windows.Selected < 0 || _windows.Selected >= _windowList.Count)
        {
            SetStatus("Escolha a janela que será capturada.", "WarnBrush");
            return false;
        }

        var chosen = _windowList[_windows.Selected];
        var current = await Task.Run(() => CaptureCatalog.Windows().FirstOrDefault(w => w.Handle == chosen.Handle));
        if (current is null)
        {
            SetStatus("A janela escolhida foi fechada ou minimizada. Atualize a lista e escolha de novo.", "WarnBrush");
            RefreshWindows();
            return false;
        }

        var list = _windowList.ToList();
        list[_windows.Selected] = current;
        _windowList = list;
        return true;
    }

    /// <summary>Monta a configuração a partir do que está na tela. <paramref name="write"/> grava a imagem do QR do Pix (só ao iniciar ou aplicar, para não escrever em disco a cada segundo).</summary>
    private string _encoderSwapNote = "";

    private (StudioConfig? Config, string? Error) BuildConfig(bool write)
    {
        if (_ffmpegPath is null || _encoders.Count == 0) return (null, "O motor de vídeo ainda está sendo preparado ou a placa ainda está sendo testada. Aguarde alguns segundos.");
        if (!_outRecord && !_outStream && !_outReplay && !_rehearsing && _linkReceiver is null) return (null, "Marque pelo menos uma opção: gravar, transmitir ou replay.");

        // ---- origem
        CaptureSource? source;
        string? game = null;
        var displays = _displayList.Count > 0 ? _displayList : new[] { new DisplayInfo(0, "", new PixelRect(0, 0, ScreenInfo.Primary.Width, ScreenInfo.Primary.Height), true) };
        if (_sourceTab == 0)
        {
            source = CaptureRules.ForDisplay(displays[Math.Clamp(_displayIndex, 0, displays.Count - 1)]);
        }
        else if (_sourceTab == 2)
        {
            source = CardSource();
            if (source is null) return (null, "Escolha a placa de captura em Captura › Placa de captura.");
        }
        else
        {
            if (_windows.Selected < 0 || _windows.Selected >= _windowList.Count) return (null, "Escolha a janela que será capturada.");
            var window = _windowList[_windows.Selected];
            game = window.ProcessName;
            source = CaptureRules.ForWindow(window, displays, gdi: _windowMode == 1);
            if (source is null) return (null, "A janela está fora da área visível das telas.");
        }

        // ---- cenas: cada uma pode ter a sua tela ou janela; com várias, todas ficam montadas para trocar sem reiniciar
        var fallback = source;
        var sceneCapture = ResolveCapture(SceneCaptureItem(CurrentScene), fallback, displays, out string? captureProblem);
        if (sceneCapture is null) return (null, captureProblem);
        source = sceneCapture;
        LivePlan? live = null;
        if (StudioScenes.CanGoLive(_s, CurrentVertical() is not null || CurrentVerticalCopy() is not null))
        {
            var (plan, planProblem) = PlanLiveScenes(fallback, displays);
            if (plan is null) return (null, planProblem);
            live = plan;
            source = plan.Captures[plan.Scenes[plan.Active].Capture];
        }

        // ---- codificador
        var encoder = _encoders[Math.Min(_encoderIndex, _encoders.Count - 1)];

        // ---- transmissão
        StreamTarget? target = null;
        if (_outStream)
        {
            var service = (StreamService)Math.Clamp(_s.StudioStreamService, 0, 3);
            // a live usa o melhor codec que a plataforma recebe (AV1 no YouTube; H.264 na Twitch, Facebook e outras), do mesmo fabricante da placa
            // com outras plataformas marcadas, vale o codec que todas aceitam (H.264 se alguma não for o YouTube)
            var strictest = _s.StudioExtraStreams.Any(e => e.Service != (int)StreamService.YouTube) ? StreamService.Twitch : service;
            var forStream = EncoderChoice.ForStream(_encoders, encoder, strictest);
            if (forStream is null) return (null, $"A {PlatformSpecs.For(service).Name} só recebe vídeo em H.264, e a sua placa não tem esse codificador funcionando. Atualize o driver da placa de vídeo.");
            // a plataforma não recebe o codec escolhido (ex.: AV1 na Twitch): avisa qual vai no lugar, uma vez por escolha
            string swap = forStream == encoder ? "" : $"{(strictest == service ? PlatformSpecs.For(service).Name : "Uma das plataformas")} só recebe H.264: a live vai em {forStream.Title}.";
            if (write && swap.Length > 0 && swap != _encoderSwapNote) SetStatus(swap, "MutedBrush");
            if (write) _encoderSwapNote = swap;
            encoder = forStream;
            if (!_rehearsing) target = new StreamTarget(service, _customUrl.Text, _key.Password);   // no ensaio: o mesmo codec da live, sem enviar
        }

        // ---- câmeras
        var cameras = new List<CameraOverlay>();
        foreach (var cam in live?.CameraSettings ?? _s.StudioCameras.Where(c => c.On).ToList())
        {
            if (!CameraOverlay.IsValidName(cam.Name)) return (null, "Escolha a câmera na aba Câmeras (clique em Procurar câmeras) ou desligue-a.");
            var camFilter = PresetFilter(cam.Preset, cam.Mirror);
            cameras.Add(new CameraOverlay(cam.Name!, (CameraCorner)Math.Clamp(cam.Corner, 0, 3), cam.Percent, cam.Frame, camFilter.IsNeutral ? null : camFilter));
        }

        // ---- Pix
        PixOverlay? pix = null;
        string? pixPayload = null;
        if (live?.Pix ?? _s.StudioPixOn)
        {
            if (_s.StudioPixUseOwn)
            {
                if (_s.StudioPixOwnImage is not { } own || !File.Exists(own)) return (null, "O Pix está ligado para usar o QR do seu banco, mas a imagem não foi escolhida (aba Pix).");
                pixPayload = "proprio:" + new FileInfo(own).Length + ":" + _s.StudioChannelName + ":" + _s.StudioPixNote;
                if (write)
                {
                    try { OverlayArt.SavePng(OverlayArt.RenderPixOwn(own, _s.StudioChannelName, _s.StudioPixNote), PixImagePath); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, "Não foi possível preparar a imagem do Pix: " + ex.Message); }
                }
            }
            else
            {
                if (_pixPayload is null) return (null, "O QR do Pix está ligado mas faltam dados (aba Pix): chave, nome e cidade. Preencha ou desligue.");
                pixPayload = _pixPayload;
                if (write)
                {
                    try { PixImage.SavePng(PixImage.Render(_pixPayload, string.IsNullOrWhiteSpace(_s.StudioPixNote) ? "Apoie via Pix" : _s.StudioPixNote, PixPayload.Clean(_s.StudioPixName, 25)), PixImagePath); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, "Não foi possível preparar a imagem do Pix: " + ex.Message); }
                }
            }

            pix = new PixOverlay(PixImagePath, (CameraCorner)Math.Clamp(_s.StudioPixCorner, 0, 3), _s.StudioPixPercent, _s.StudioPixEveryMinutes, _s.StudioPixShowSeconds);
        }

        // ---- identidade do canal e filtro de imagem
        List<OverlayLayer> layers;
        // logo pela camada do programa: não entra no FFmpeg como imagem (assim mudar o logo não reinicia nada)
        // (só com o logo ligado: a camada custa um pouco de processamento em cada quadro)
        bool overlayLogo = _s.StudioLiveOverlay && (live?.Logo ?? _s.StudioLogoOn);
        try { layers = live is { } lp ? BuildLayers(write, lp.Intro, lp.Lower, lp.Logo && !overlayLogo) : BuildLayers(write, _s.StudioIntroOn, _s.StudioLowerOn, _s.StudioLogoOn && !overlayLogo); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return (null, "Não foi possível preparar as camadas do canal: " + ex.Message); }
        var imageFilter = CurrentFilter();

        // ---- vídeo vertical e legendas
        var vertical = CurrentVertical();
        if (vertical?.Validate() is { } verticalProblem) return (null, verticalProblem);
        var verticalCopy = CurrentVerticalCopy();
        if (verticalCopy?.Validate() is { } copyProblem) return (null, copyProblem);
        StreamTarget? verticalTarget = null;
        if (VerticalLiveWanted && !_s.StudioVerticalOn && !_rehearsing)
        {
            if (!_s.StudioVerticalCopy) return (null, "A live vertical sai junto com a horizontal: escolha \"Os dois\" na prévia (ou desligue a live vertical em Live › Conexão e qualidade).");
            if (VerticalLiveKey().Length == 0) return (null, "Falta a chave da live vertical (Live › Conexão e qualidade › Live vertical).");
            if (encoder.Codec != VideoCodec.H264) return (null, "A live vertical exige um codificador H.264.");
            verticalTarget = VerticalLive.Target((VerticalPlatform)Math.Clamp(_s.StudioVLivePlatform, 0, 3), _s.StudioVLiveUrl, VerticalLiveKey());
        }
        var captions = CurrentCaptions();
        if (captions is not null && !SpeechInstaller.IsInstalled) return (null, "Baixe o modelo de voz na aba Vertical para usar as legendas.");

        // ---- áudio
        AudioConfig? audio = null;
        // som da placa: quando a imagem vem de uma placa (a da cena ou a de baixo da prévia), em qualquer cena
        bool usesCard = ActiveCard() is not null || _s.StudioScenes.Any(sc => SceneCaptureItem(sc) is { CaptureMode: 4, Card: not null });
        string? cardAudio = usesCard && _s.StudioCardAudio ? _s.StudioCardAudioId : null;
        if (_s.StudioSystemAudio || _s.StudioMicAudio || cardAudio is not null)
        {
            string? outputId = _outputs.Selected > 0 && _outputs.Selected - 1 < _outList.Count ? _outList[_outputs.Selected - 1].Id : null;
            string? micId = _mics.Selected > 0 && _mics.Selected - 1 < _micList.Count ? _micList[_mics.Selected - 1].Id : null;
            audio = new AudioConfig(_s.StudioSystemAudio, outputId, (float)_s.StudioSystemVolume, _s.StudioMicAudio, micId, (float)_s.StudioMicVolume, (VoiceEffect)Math.Clamp(_s.StudioVoiceEffect, 0, 2), CurrentAudioProcessing(),
                cardAudio);
        }

        // ---- qualidade da gravação vertical (redes sociais): codificador, quadros, taxa ou qualidade constante próprios
        var vEncoder = _encoders.FirstOrDefault(e => e.FfmpegName == _s.StudioVRecEncoder);
        EncoderQuality? vEffort = _s.StudioVRecEffort >= 0 ? (EncoderQuality)Math.Clamp(_s.StudioVRecEffort, 0, 2) : null;
        var mainEncoder = encoder;
        int mainFps = _s.StudioFps, mainMbps = _s.StudioBitrateMbps, mainQuality = 0;
        var mainEffort = (EncoderQuality)Math.Clamp(_s.StudioEncoderQuality, 0, 2);
        if (vertical is not null && target is null)
        {
            // o vídeo principal é o vertical e só está gravando: valem as escolhas da gravação vertical
            if (vEncoder is not null) mainEncoder = vEncoder;
            if (_s.StudioVRecFps > 0) mainFps = _s.StudioVRecFps;
            if (_s.StudioVRecMbps > 0) mainMbps = _s.StudioVRecMbps;
            mainQuality = _s.StudioVRecQuality;
            if (vEffort is { } effort) mainEffort = effort;
        }

        var config = new StudioConfig(source, game, Resolutions[Math.Clamp(_s.StudioResolution, 0, Resolutions.Length - 1)].Height,
            mainFps, mainEncoder, mainMbps, _outRecord, _s.StudioMp4, target, _outReplay, _s.StudioReplaySeconds, _s.StudioReplayBeep, audio,
            _s.StudioStreamCapMbps, _s.StudioAudioKbps, mainEffort, cameras, pix, pixPayload,
            imageFilter.IsNeutral ? null : imageFilter, layers, LayersKey(), vertical, captions, verticalCopy,
            live?.Captures, live?.Layouts(layers), live?.Active ?? 0, (SceneTransition)Math.Clamp(_s.StudioSceneTransition, 0, 1), _s.StudioProgramView,
            verticalCopy is not null ? verticalTarget : null, (VerticalPlatform)Math.Clamp(_s.StudioVLivePlatform, 0, 3),
            vEncoder, _s.StudioVRecMbps, _s.StudioVRecQuality, vEffort, _s.StudioVRecFps, mainQuality,
            _s.StudioVRecPostMp4 && (vertical is not null || verticalCopy is not null), LiveOverlay: overlayLogo,
            ExtraStreams: target is null ? null : ExtraTargets(),
            // MB Link ligado neste PC (o do jogo): manda a imagem e o som para o PC da live pareado
            LinkOutput: _linkReceiver is { } receiver && !_rehearsing ? MbLink.OutputUrl(receiver) : null,
            // modo Ultra da gravação com H.265 ou AV1: 10 bits (sem faixas no céu e nas sombras); se a placa recusar, sai em 8 bits
            TenBit: target is null && _s.StudioRecordMode == (int)StudioMode.Ultra && mainEncoder.Codec != VideoCodec.H264 && mainEncoder.Kind != EncoderKind.Software);
        // ensaio: tudo igual à live, mas sem gravar, transmitir, replay nem a cópia vertical
        if (_rehearsing) config = config with { Record = false, Stream = null, Replay = false, VerticalStream = null, VerticalCopy = null, PostMp4 = false, Rehearsal = true };
        return (config, null);
    }

    /// <summary>Guarda o que precisa ficar para a próxima vez (nunca a chave de transmissão em texto: só protegida pelo Windows).</summary>
    private void PersistSettings(StreamTarget? target)
    {
        if (target is not null && target.PathSecret is null) _s.StudioCustomUrl = target.CustomUrl;
        _s.StudioOutputId = _outputs.Selected > 0 && _outputs.Selected - 1 < _outList.Count ? _outList[_outputs.Selected - 1].Id : null;
        _s.StudioMicId = _mics.Selected > 0 && _mics.Selected - 1 < _micList.Count ? _micList[_mics.Selected - 1].Id : null;
        _s.StudioChatId = _chatId.Text.Trim();
        _s.StudioRememberKey = _remember.IsChecked == true;
        try
        {
            _s.StudioProtectedKey = _s.StudioRememberKey && _key.Password.Length > 0 ? SecretStore.Protect(_key.Password) : null;
        }
        catch (CryptographicException)
        {
            _s.StudioProtectedKey = null;
            SetStatus("Não foi possível guardar a chave com segurança; ela não será lembrada.", "WarnBrush");
        }
        _s.Save();
    }

    // ---------------------------------------------------------------- mudar com o estúdio ligado

    /// <summary>Compara o que está na tela com o que está no ar e mostra a barra "Aplicar agora" quando há diferença.</summary>
    private void UpdatePending()
    {
        if (!_studio.IsRunning || _studio.Config is not { } running || _applying)
        {
            _pending.Visibility = Visibility.Collapsed;
            return;
        }

        var (wanted, error) = BuildConfig(write: false);
        if (wanted is null)
        {
            _pendingText.Text = "Há uma mudança que ainda não dá para aplicar: " + (error ?? "confira as configurações") + " A captura segue como estava.";
            _pendingButton.IsEnabled = false;
            _pending.Visibility = Visibility.Visible;
            return;
        }

        bool different = StudioController.Signature(wanted) != StudioController.Signature(running);
        // no modo estúdio, a cena nova na prévia entra no ar pelo botão Transição (não pela barra)
        if (_s.StudioSceneStudioMode && _airScene is not null && _airScene != CurrentScene) different = false;
        _pendingText.Text = "Você mudou configurações que só entram no ar reiniciando a captura. Aplicar agora faz a transmissão reconectar por alguns segundos e a gravação continuar em um arquivo novo; o replay recomeça vazio.";
        _pendingButton.IsEnabled = true;
        _pending.Visibility = Vis(different);
    }

    /// <summary>Reinicia a captura com o que está na tela. Devolve true quando aplicou.</summary>
    private async Task<bool> ApplyAsync()
    {
        if (!_studio.IsRunning || _applying) return false;
        var (config, error) = BuildConfig(write: true);
        if (config is null)
        {
            SetStatus(error ?? "Não foi possível aplicar.", "WarnBrush");
            return false;
        }

        if (!_restartWarned)
        {
            var ask = MessageBox.Show(
                "Para aplicar, o MB Extreme reinicia a captura:\n\n• a transmissão sai do ar por alguns segundos e reconecta sozinha;\n• a gravação continua num arquivo novo (o anterior fica salvo);\n• o replay instantâneo recomeça vazio.\n\nMudar o volume do microfone e do som do PC e mutar não precisa reiniciar. Aplicar agora?",
                "Aplicar mudanças ao vivo", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes) return false;
            _restartWarned = true;
        }

        PersistSettings(config.Stream);
        _applying = true;
        _pending.Visibility = Visibility.Collapsed;
        SetStatus("Aplicando as mudanças...");
        bool applied = false;
        try
        {
            await ReleaseCardPreviewAsync(config);
            await _studio.RestartAsync(config);
            SetStatus("Mudanças aplicadas. " + config.Source.Description, "OkBrush");
            applied = true;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or Win32Exception)
        {
            SetStatus("Não foi possível aplicar (o estúdio parou): " + StudioCommand.MaskSecrets(ex.Message, (config.ExtraStreams ?? Array.Empty<StreamTarget>()).Cast<StreamTarget?>().Append(config.Stream).Append(config.VerticalStream).ToArray()), "BadBrush");
        }
        finally
        {
            _applying = false;
        }

        RefreshState();
        RefreshFiles();
        return applied;
    }

    private void ToggleMute(bool microphone, bool mute)
    {
        if (!_studio.IsRunning) return;
        float configured = (float)(microphone ? _s.StudioMicVolume : _s.StudioSystemVolume);
        _studio.SetVolume(microphone, mute ? 0f : Math.Max(configured, 0.05f));
        RefreshMuteButtons();
    }

    private void RefreshMuteButtons()
    {
        bool running = _studio.IsRunning;
        bool mic = running && _studio.Session.HasMicrophone;
        bool sys = running && _studio.Session.HasSystemAudio;
        _muteMic.Visibility = Vis(mic);
        _muteSystem.Visibility = Vis(sys);
        if (mic)
        {
            bool muted = _studio.GetVolume(true) <= 0.001f;
            _muteMic.Content = muted ? "Microfone: mudo (clique para ligar)" : "Microfone: ligado (clique para mutar)";
            _muteMic.Style = (Style)FindResource(muted ? "GhostButton" : "PrimaryButton");
        }
        if (sys)
        {
            bool muted = _studio.GetVolume(false) <= 0.001f;
            _muteSystem.Content = muted ? "Som do PC: mudo (clique para ligar)" : "Som do PC: ligado (clique para mutar)";
            _muteSystem.Style = (Style)FindResource(muted ? "GhostButton" : "PrimaryButton");
        }
    }

    private async Task EndAsync()
    {
        _stop.IsEnabled = false;
        if (AppServices.Recorder.IsRecording)
        {
            string? avi = AppServices.Recorder.Stop();
            if (avi is not null) SetStatus("Gravação salva em " + avi, "OkBrush");
        }
        else
        {
            SetStatus("Finalizando o arquivo...");
            bool wasRehearsal = _rehearsing;
            string? file = await Task.Run(_studio.Stop);
            _rehearsing = false;
            SetStatus(wasRehearsal ? "Ensaio encerrado. Nada foi transmitido nem gravado." : file is null ? "Estúdio encerrado." : "Gravação salva em " + file, "OkBrush");
        }

        RefreshState();
        RefreshFiles();
    }

    private void ToggleAvi()
    {
        try
        {
            if (AppServices.Recorder.IsRecording) { _ = EndAsync(); return; }
            if (_studio.IsRunning) { SetStatus("Pare o estúdio antes de usar o modo compatível.", "WarnBrush"); return; }
            string file = AppServices.Recorder.Start("tela", AviRates[_aviRate], AviScales[_aviScale]);
            SetStatus("Gravando em " + file);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            SetStatus("Não foi possível gravar: " + ex.Message, "BadBrush");
        }

        RefreshState();
    }

    private void OnNotice(string message, bool ok)
    {
        SetStatus(message, ok ? "OkBrush" : "WarnBrush");
        RefreshFiles();
    }

    // ---------------------------------------------------------------- estado em tempo real

    private void RefreshState()
    {
        bool running = _studio.IsRunning || AppServices.Recorder.IsRecording;
        _start.IsEnabled = !running;
        _stop.IsEnabled = running;
        _saveReplay.IsEnabled = _studio.IsRunning && _studio.Config?.Replay == true;
        _saveReplay.Visibility = Vis(_saveReplay.IsEnabled);
        RefreshTopBar();
        // com o estúdio ligado as configurações continuam editáveis: o que exige reiniciar aparece na barra "Aplicar agora"
        if (!running) _pending.Visibility = Visibility.Collapsed;
        RefreshMuteButtons();
        if (_s.StudioCaptionOn && _settingsTab == 1) RefreshCaptionNow();
        if (_settingsTab == 3) RefreshLimiterNow();
        RefreshRecBadge();
        RefreshBigStart();
        RebuildScenesUi();
        _live.Visibility = Vis(_studio.IsRunning);
        bool streaming = _studio.IsRunning && _studio.Config?.Stream is not null;
        if (streaming && !_wasStreaming) { _viewers.Reset(); _hasStats = false; if (_s.StudioStatsOn) _ = RefreshStatsAsync(false); }
        if (streaming && !_wasStreaming && _s.StudioChatAuto && _chatPanel is { IsConnected: false }) { _chatPanel.Connect(); ShowChatWindow(); }
        if (!streaming && _wasStreaming && _chatPanel is { IsConnected: true }) _chatPanel.Disconnect();
        _wasStreaming = streaming;
        UpdateStatsVisibility();
        _liveButtons.Visibility = Vis(_studio.Config?.Stream is not null && _studio.IsRunning);
        _wasRunning = running;
    }

    private void Tick()
    {
        _rate = _net.Sample();
        _netNow.Text = $"↑ {_rate.Up:0.0} Mbps enviando · ↓ {_rate.Down:0.0} Mbps recebendo (toda a internet deste PC)";

        // um atalho pode ter ligado ou parado o estúdio sem passar por esta tela
        bool nowRunning = _studio.IsRunning || AppServices.Recorder.IsRecording;
        if (nowRunning != _wasRunning)
        {
            RefreshState();
            RefreshFiles();
        }

        RefreshInfoLine();
        if (++_tickCount % 2 == 0) UpdatePending();
        var session = _studio.Session;
        if (session.EndedUnexpectedly)
        {
            string? last = session.LastMessage;
            _studio.Stop();
            SetStatus("O estúdio terminou sozinho" + (last is null ? "." : ": " + last), "WarnBrush");
            RefreshState();
            RefreshFiles();
            return;
        }

        if (session.IsRunning)
        {
            var p = session.Progress;
            var elapsed = DateTime.Now - session.StartedAt;
            string text = $"{elapsed:hh\\:mm\\:ss} · {p.Fps:0} fps · {p.BitrateKbps / 1000:0.0} Mbps · {p.TotalBytes / 1_048_576.0:0} MB";
            if (p.DroppedFrames > 0) text += $" · {p.DroppedFrames} quadros perdidos";
            if (session.Request?.Stream is { } stream) text = (session.StreamDropped ? "⚠ Transmissão com problema · " : $"● AO VIVO em {stream.DisplayName} · ") + text;
            _liveText.Text = text;
            _liveNet.Text = $"Internet agora: ↑ {_rate.Up:0.0} Mbps enviando · ↓ {_rate.Down:0.0} Mbps recebendo" +
                            (session.Request?.Stream is null ? "" : $" · a transmissão usa cerca de {p.BitrateKbps / 1000:0.0} Mbps do envio");
            if (session.Request?.Stream is not null)
            {
                var health = StreamHealthRules.Evaluate(p.Fps, _studio.Config?.Fps ?? 0, p.BitrateKbps, (_studio.Config?.BitrateMbps ?? 0) * 1000.0, p.DroppedFrames, (long)(p.Fps * p.Elapsed.TotalSeconds) + p.DroppedFrames, session.StreamDropped);
                _health.Text = health.Message;
                _health.Foreground = Brush(health.Level switch { StreamHealthLevel.Good => "OkBrush", StreamHealthLevel.Warning => "WarnBrush", _ => "BadBrush" });
                _health.Visibility = Visibility.Visible;
            }
            else _health.Visibility = Visibility.Collapsed;
            _liveText.Foreground = Brush(session.StreamDropped ? "WarnBrush" : "TextBrush");
            _level.Visibility = Vis(session.HasAudio);
            _level.Value = Math.Min(100, session.AudioPeak * 100);

            if (_studio.Config?.Replay == true && session.ReplayPath is { } folder)
            {
                int ready = ReplayBuffer.SelectSegments(ReplayBuffer.ListSegments(folder), _studio.Config.ReplaySeconds).Count * StudioCommand.SegmentSeconds;
                _replayText.Text = $"Replay pronto: {ready} s de {_studio.Config.ReplaySeconds} s" + (_studio.HotkeyActive && HotkeyBinding.Parse(_s.StudioHotkeySave) is { } hk ? $" · {hk.Text} salva o clipe" : "");
                _replayText.Visibility = Visibility.Visible;
            }
            else _replayText.Visibility = Visibility.Collapsed;

            var warnings = session.Warnings;
            _warnings.Text = string.Join("\n", warnings.TakeLast(3));
            _warnings.Visibility = Vis(warnings.Count > 0);
            return;
        }

        var avi = AppServices.Recorder;
        if (avi.IsRecording)
            SetStatus($"Gravando (modo compatível) {DateTime.Now - avi.StartedAt:mm\\:ss} · {avi.CurrentBytes / 1_048_576.0:0} MB");
    }

    // ---------------------------------------------------------------- arquivos

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(StudioController.Folder);
            Open(StudioController.Folder);
        }
        catch (IOException ex)
        {
            SetStatus(ex.Message, "BadBrush");
        }
    }

    private static readonly string[] VideoExtensions = { ".avi", ".mkv", ".mp4" };

    private void RefreshFiles()
    {
        _files.Children.Clear();
        var files = new List<string>();
        try
        {
            foreach (string folder in new[] { StudioController.Folder, StudioController.ClipsFolder })
                if (Directory.Exists(folder))
                    files.AddRange(Directory.GetFiles(folder).Where(f => VideoExtensions.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        if (files.Count == 0)
        {
            _files.Children.Add(Muted("Nada gravado ainda."));
            return;
        }

        foreach (string file in files.OrderByDescending(f => File.GetCreationTime(f)).Take(20))
        {
            var info = new FileInfo(file);
            bool clip = info.Name.StartsWith("Replay_", StringComparison.OrdinalIgnoreCase);
            _files.Children.Add(FileRow(file, info, clip));
        }
    }

    /// <summary>Linha enxuta: nome, tamanho e data numa linha só, com botões pequenos.</summary>
    private Border FileRow(string file, FileInfo info, bool clip)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
        text.Inlines.Add(new System.Windows.Documents.Run((clip ? "🎬 " : "") + info.Name) { FontWeight = FontWeights.SemiBold });
        text.Inlines.Add(new System.Windows.Documents.Run($"   {info.Length / 1_048_576.0:0.0} MB · {info.CreationTime:dd/MM/yyyy HH:mm}") { Foreground = Brush("MutedBrush") });
        grid.Children.Add(text);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, action, primary) in new (string, Action, bool)[] { ("Abrir", () => Open(file), true), ("Enviar", () => OpenUploadDialog(file), false), ("Excluir", () => Delete(file), false) })
        {
            var button = new Button { Content = label, Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"), Padding = new Thickness(10, 3, 10, 3), FontSize = 11, Margin = new Thickness(6, 0, 0, 0) };
            var act = action;
            button.Click += (_, _) => act();
            buttons.Children.Add(button);
        }
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);

        return new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 4), Child = grid };
    }

    private void Delete(string file)
    {
        if (MessageBox.Show($"Excluir {System.IO.Path.GetFileName(file)}?\n\nO arquivo é apagado de vez.", "Excluir vídeo",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus("Não foi possível excluir: " + ex.Message, "BadBrush");
        }

        RefreshFiles();
    }

    // ---------------------------------------------------------------- lista de escolha

    /// <summary>Lista rolável de opções com uma escolhida (amarela).</summary>
    private sealed class PickList : ScrollViewer
    {
        private readonly StackPanel _items = new();
        private readonly FrameworkElement _owner;
        private readonly List<Button> _buttons = new();

        public PickList(FrameworkElement owner, double maxHeight)
        {
            _owner = owner;
            MaxHeight = maxHeight;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Content = _items;
            Margin = new Thickness(0, 6, 0, 0);
        }

        public int Selected { get; private set; } = -1;

        public event Action<int>? Picked;

        public void SetItems(IReadOnlyList<string> names, int selected)
        {
            _items.Children.Clear();
            _buttons.Clear();
            for (int i = 0; i < names.Count; i++)
            {
                int index = i;
                var button = new Button
                {
                    Content = new TextBlock { Text = names[i], TextTrimming = TextTrimming.CharacterEllipsis },
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 3),
                    Padding = new Thickness(10, 4, 10, 4),
                    FontSize = 12,
                };
                button.Click += (_, _) => Select(index, true);
                _buttons.Add(button);
                _items.Children.Add(button);
            }

            Select(names.Count == 0 ? -1 : Math.Clamp(selected, 0, names.Count - 1), false);
        }

        private void Select(int index, bool notify)
        {
            Selected = index;
            for (int i = 0; i < _buttons.Count; i++)
                _buttons[i].Style = (Style)_owner.FindResource(i == index ? "PrimaryButton" : "GhostButton");
            if (notify) Picked?.Invoke(index);
        }
    }
}
