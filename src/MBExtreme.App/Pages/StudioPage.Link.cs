using System.Net;
using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Recording;
using MBExtreme.Core.Settings;

namespace MBExtreme.UI.Pages;

/// <summary>
/// MB Link: live com 2 PCs pela rede da casa. No PC do jogo, "Enviar para outro PC" captura e manda a imagem e o som (codificados no
/// chip de vídeo da placa) só para o PC da live que digitou o código. No PC da live, "PC na rede" vira o fundo da cena e o resto
/// (cenas, câmera, Pix, a live e a gravação) é feito lá.
/// </summary>
public sealed partial class StudioPage
{
    private MbLinkHost? _linkHost;
    private MbLinkFinder? _linkFinder;
    private IPAddress? _linkReceiver;
    private string? _linkReceiverName;
    private MbLinkBeacon _linkBeacon = new("PC", 1920, 1080, 60, "h264");
    private readonly TextBlock _linkStatus = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };

    // ================================================================= PC da live: "PC na rede" como fonte da cena

    /// <summary>O PC do jogo da cena escolhida (fonte em "PC na rede"), ou null.</summary>
    private CaptureSource? SceneLinkSource() => SceneCaptureItem(CurrentScene) is { CaptureMode: 5 } item ? LinkSourceFor(item) : null;

    private static CaptureSource? LinkSourceFor(StudioSceneItem item)
    {
        if (!IPAddress.TryParse(item.LinkIp, out var ip) || !MbLink.IsLocal(ip)) return null;
        int w = Math.Clamp(item.LinkWidth, 160, 7680), h = Math.Clamp(item.LinkHeight, 120, 4320);
        return new CaptureSource(SourceKind.NetworkLink, 0, new PixelRect(0, 0, w, h), "PC na rede: " + (item.LinkHost ?? ip.ToString()), MbLink.InputUrl(ip));
    }

    private MbLinkFinder Finder()
    {
        if (_linkFinder is null)
        {
            _linkFinder = new MbLinkFinder();
            _linkFinder.Start();
        }
        return _linkFinder;
    }

    /// <summary>"+ Adicionar fonte › PC na rede": a cena passa a mostrar o PC do jogo e abre a janela para conectar.</summary>
    private void AddLinkToScene()
    {
        var scene = CurrentScene;
        var item = SceneCaptureItem(scene);
        if (item is null)
        {
            item = new StudioSceneItem { Kind = StudioSceneItemKind.Capture, Locked = true };
            scene.Items.Insert(0, item);
        }
        item.CaptureMode = 5;
        Finder();
        SceneChanged();
        RefreshCaptureButton();
        OpenSourceSettings(item);
    }

    private void LinkSceneEditor(StudioSceneItem item, StackPanel panel, Action rebuild)
    {
        var finder = Finder();
        panel.Children.Add(Muted("No PC do jogo, abra o MB Extreme › Estúdio › Live › \"Live com 2 PCs\" e clique em Começar a enviar. Ele aparece aqui sozinho.", 11.5));
        var hosts = finder.Hosts;
        if (hosts.Count == 0)
        {
            panel.Children.Add(Muted("Procurando o PC do jogo na rede... Os dois PCs precisam estar na mesma rede (de preferência no cabo).", 12));
            _ = Dispatcher.InvokeAsync(async () => { await Task.Delay(1500); if (finder.Hosts.Count > 0) rebuild(); });
        }
        else
        {
            int selected = Math.Max(0, hosts.ToList().FindIndex(h => h.Address.ToString() == item.LinkIp || h.Name == item.LinkHost));
            panel.Children.Add(Field("PC do jogo", Chips(hosts.Select(h => h.Title).ToList(), selected, i =>
            {
                item.LinkHost = hosts[i].Name;
                item.LinkIp = hosts[i].Address.ToString();
                rebuild();
            }), 100));
            if (item.LinkIp is null || hosts.All(h => h.Address.ToString() != item.LinkIp)) { item.LinkHost = hosts[selected].Name; item.LinkIp = hosts[selected].Address.ToString(); }
        }

        var code = new TextBox { Text = item.LinkCode is { } c ? MbLink.ShowCode(c) : "", Width = 140, FontSize = 16, Padding = new Thickness(8, 4, 8, 4), MaxLength = 7 };
        var connect = SmallButton("Conectar", async (_, _) =>
        {
            if (!IPAddress.TryParse(item.LinkIp, out var ip)) { _linkStatus.Text = "Escolha o PC do jogo na lista."; return; }
            _linkStatus.Text = "Conectando...";
            var reply = await MbLinkFinder.PairAsync(ip, code.Text, Environment.MachineName);
            _linkStatus.Text = reply.Message;
            if (!reply.Ok) return;
            item.LinkCode = MbLink.NormalizeCode(code.Text);
            if (reply.Width > 0) { item.LinkWidth = reply.Width; item.LinkHeight = reply.Height; }
            SceneChanged();
            RefreshCaptureButton();
            UpdatePlan();
            StopScreenFeed();   // a prévia abre com o vídeo que começa a chegar
            _linkStatus.Text = $"Conectado a {item.LinkHost}. A imagem aparece na prévia em instantes.";
        });
        panel.Children.Add(Field("Código", new StackPanel { Orientation = Orientation.Horizontal, Children = { code, connect } }, 100));
        panel.Children.Add(Muted("O código aparece no PC do jogo. Digita uma vez: nas próximas, este PC reconecta sozinho.", 11));
        panel.Children.Add(UiTree.Free(_linkStatus));
        panel.Children.Add(Muted("Na primeira vez, o Windows pergunta se o MB Extreme pode usar a rede: marque Redes privadas e clique em Permitir (nos dois PCs).", 11));
        var again = SmallButton("Procurar de novo", (_, _) => rebuild());
        again.HorizontalAlignment = HorizontalAlignment.Left;
        again.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(again);
    }

    /// <summary>
    /// Antes de começar a live, confirma o pareamento das cenas que usam o PC do jogo (o PC do jogo passa a mandar para o endereço atual
    /// deste PC, mesmo que ele tenha mudado). Se o PC do jogo mudou de endereço, acha pelo nome.
    /// </summary>
    private async Task EnsureLinkPairedAsync()
    {
        var items = _s.StudioScenes.Select(SceneCaptureItem).Where(i => i is { CaptureMode: 5, LinkCode: not null }).Cast<StudioSceneItem>().ToList();
        if (items.Count == 0) return;
        var hosts = Finder().Hosts;
        foreach (var item in items)
        {
            if (hosts.FirstOrDefault(h => h.Name == item.LinkHost) is { } seen) item.LinkIp = seen.Address.ToString();
            if (!IPAddress.TryParse(item.LinkIp, out var ip)) continue;
            var reply = await MbLinkFinder.PairAsync(ip, item.LinkCode!, Environment.MachineName);
            if (!reply.Ok) SetStatus($"O PC do jogo ({item.LinkHost}) não respondeu: {reply.Message}", "WarnBrush");
        }
        _s.Save();
    }

    // ================================================================= PC do jogo: "Enviar para outro PC"

    private void OpenLinkSender() => ShowEditor("Enviar para outro PC (MB Link)", LinkSenderPanel(), null, 600);

    private StackPanel LinkSenderPanel()
    {
        var panel = new StackPanel();
        panel.Children.Add(Muted("Live com 2 PCs: este PC (o do jogo) só captura e manda a imagem e o som pelo cabo de rede. O outro PC monta as cenas, faz a live e a gravação. O peso da live sai daqui.", 12));
        panel.Children.Add(Muted("O que vai: a fonte do jogo e o som do Áudio do Estúdio, como estão configurados aqui. Neste PC, deixe Gravar e Transmitir desligados.", 11.5));
        var labels = new[] { "Leve · 20 Mbps", "Equilibrada · 40 Mbps", "Máxima · 80 Mbps" };
        var qualityBox = new StackPanel();
        void BuildQuality()
        {
            qualityBox.Children.Clear();
            int q = Math.Max(0, Array.IndexOf(MbLink.Qualities, _s.StudioLinkMbps));
            qualityBox.Children.Add(Field("Qualidade na rede", Chips(labels, q, i => { _s.StudioLinkMbps = MbLink.Qualities[i]; _s.Save(); BuildQuality(); }), 130));
            qualityBox.Children.Add(LinkSuggestion(BuildQuality));
        }
        BuildQuality();
        panel.Children.Add(qualityBox);

        string code = _s.StudioLinkCode ??= MbLink.NewCode();
        _s.Save();
        var codeText = new TextBlock { Text = MbLink.ShowCode(code), FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Brush("AccentBrush"), FontFamily = new System.Windows.Media.FontFamily("Consolas") };
        panel.Children.Add(Field("Código", codeText, 130));
        panel.Children.Add(Muted("No PC da live: Cenas › + Adicionar fonte › PC na rede, escolha este PC e digite o código.", 11));

        var start = SmallButton(_linkHost is null ? "Começar a enviar" : "Parar de enviar", async (_, _) => { if (_linkHost is null) StartLinkHost(); else await StopLinkAsync(); });
        start.HorizontalAlignment = HorizontalAlignment.Left;
        start.Margin = new Thickness(0, 10, 0, 6);
        panel.Children.Add(start);
        _linkStatus.Text = _linkHost is null ? "Desligado." : _linkReceiver is null ? "Esperando o PC da live conectar..." : $"Enviando para {_linkReceiverName ?? _linkReceiver.ToString()} ({_linkReceiver}).";
        panel.Children.Add(UiTree.Free(_linkStatus));
        panel.Children.Add(Muted("Na primeira vez, o Windows pergunta se o MB Extreme pode usar a rede: marque Redes privadas e clique em Permitir.", 11));
        return panel;
    }

    private void StartLinkHost()
    {
        string code = _s.StudioLinkCode ??= MbLink.NewCode();
        var area = CurrentArea();
        var (w, h) = StudioCommand.FitOutput(area.Width, area.Height, Resolutions[Math.Clamp(_s.StudioResolution, 0, Resolutions.Length - 1)].Height);
        var encoder = _encoders.Count > 0 ? _encoders[Math.Min(_encoderIndex, _encoders.Count - 1)] : FfmpegCommand.Software;
        _linkBeacon = new MbLinkBeacon(MbLink.Clean(Environment.MachineName), w, h, Math.Clamp(_s.StudioFps, 10, 240),
            encoder.Codec switch { VideoCodec.Hevc => "hevc", VideoCodec.Av1 => "av1", _ => "h264" });
        try
        {
            _linkHost = new MbLinkHost(Environment.MachineName, code, () => _linkBeacon);
            _linkHost.Paired += (ip, name) => Dispatcher.InvokeAsync(async () => await OnLinkPairedAsync(ip, name));
            _linkHost.Refused += ip => Dispatcher.InvokeAsync(() => _linkStatus.Text = $"O PC {ip} digitou um código errado.");
            _linkHost.Start();
            _linkStatus.Text = "Esperando o PC da live conectar... Código " + MbLink.ShowCode(code) + ".";
            ShowLinkMini();
            SetStatus("MB Link ligado: este PC aparece na rede para o PC da live.", "OkBrush");
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            _linkHost?.Dispose();
            _linkHost = null;
            _linkStatus.Text = "Não foi possível abrir a rede: " + ex.Message;
        }
    }

    /// <summary>O PC da live acertou o código: começa (ou recomeça) a mandar a imagem e o som para ele.</summary>
    private async Task OnLinkPairedAsync(IPAddress ip, string name)
    {
        if (_linkHost is null) return;
        bool same = ip.Equals(_linkReceiver) && _studio.IsRunning;
        _linkReceiver = ip;
        _linkReceiverName = name.Length > 0 ? name : null;
        _s.StudioLinkReceiver = ip.ToString();
        _s.Save();
        if (same) { _linkStatus.Text = $"Enviando para {name} ({ip})."; return; }
        var (config, error) = BuildConfig(write: true);
        if (config is null) { _linkStatus.Text = error ?? "Não foi possível montar o envio."; return; }
        if (!config.Record && config.Stream is null && !config.Replay) config = config with { BitrateMbps = _s.StudioLinkMbps };   // só o MB Link: a taxa é a da rede da casa
        try
        {
            await ReleaseCardPreviewAsync(config);
            if (_studio.IsRunning) await _studio.RestartAsync(config);
            else if (_ffmpegPath is { } ffmpeg) await _studio.StartAsync(ffmpeg, config);
            _linkStatus.Text = $"Enviando para {name} ({ip}).";
            SetStatus($"MB Link: enviando a imagem e o som para {name}.", "OkBrush");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException)
        {
            _linkStatus.Text = "Não foi possível começar a enviar: " + ex.Message;
        }
        RefreshState();
    }

    private async Task StopLinkAsync()
    {
        _linkHost?.Dispose();
        _linkHost = null;
        bool wasSending = _linkReceiver is not null;
        _linkReceiver = null;
        _linkStatus.Text = "Desligado.";
        CloseLinkMini();
        if (wasSending && _studio.IsRunning)
        {
            if (!_outRecord && !_outStream && !_outReplay) await Task.Run(_studio.Stop);   // só mandava para o outro PC: para tudo
            else if (BuildConfig(write: true) is { Config: { } config }) await _studio.RestartAsync(config);
        }
        RefreshState();
    }

    private void DisposeLink()
    {
        CloseLinkMini();
        _linkHost?.Dispose();
        _linkHost = null;
        _linkFinder?.Dispose();
        _linkFinder = null;
    }
}
