using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Recording;
using MBExtreme.Core.Settings;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Placa de captura como fonte da cena: acha a placa ligada (qualquer marca, pelo driver do Windows), coloca na cena e abre a imagem
/// na prévia; a resolução vai até o que a placa entrega (4K e acima) e pode ser trocada; o som da placa entra junto com o microfone.
/// </summary>
public sealed partial class StudioPage
{
    private bool _cardsSearched;
    private IReadOnlyList<string> _driverCards = Array.Empty<string>();
    private readonly Dictionary<string, IReadOnlyList<CameraMode>> _cardModeCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Procura as placas (vídeo que os programas enxergam + o que o driver mostra) e lê os modos da placa escolhida.</summary>
    private async Task SearchCardsAsync(string? card = null)
    {
        if (_ffmpegPath is null) return;
        string ffmpeg = _ffmpegPath;
        var (list, drivers) = await Task.Run(() =>
        {
            var names = CaptureDevices.Sort(FfmpegRecorder.ListCameras(ffmpeg)).Select(d => d.Name).ToList();
            return ((IReadOnlyList<string>)names, CaptureDevices.FromDrivers());
        });
        _cardList = list;
        _driverCards = drivers;
        _cardsSearched = true;
        if (card is not null) await LoadCardModesAsync(card);
    }

    private async Task LoadCardModesAsync(string card)
    {
        if (_ffmpegPath is null || !CameraOverlay.IsValidName(card)) return;
        string ffmpeg = _ffmpegPath;
        _cardModeCache[card] = await Task.Run(() => CardModeChoice.Options(FfmpegRecorder.CardModes(ffmpeg, card)));
    }

    /// <summary>"+ Adicionar fonte › Placa de captura": a placa já entra na cena e a imagem dela aparece na prévia.</summary>
    private async Task AddCardToSceneAsync()
    {
        var scene = CurrentScene;
        var item = SceneCaptureItem(scene);
        if (item is null)
        {
            item = new StudioSceneItem { Kind = StudioSceneItemKind.Capture, Locked = true };
            scene.Items.Insert(0, item);
        }
        item.CaptureMode = 4;
        SetStatus("Procurando a placa de captura...");
        await SearchCardsAsync();
        if (item.Card is null || !_cardList.Contains(item.Card)) item.Card = CaptureDevices.Guess(_cardList) ?? item.Card;
        if (item.Card is { } card)
        {
            await LoadCardModesAsync(card);
            if (_ffmpegPath is { } ffmpeg) await Task.Run(() => FfmpegRecorder.EnsureCardMode(ffmpeg, card, item.CardMode));
            SetStatus($"Placa de captura \"{card}\" na cena \"{scene.Name}\". A imagem aparece na prévia em instantes.", "OkBrush");
        }
        else
        {
            SetStatus("Não achei placa de captura ligada. Confira o cabo e o driver; a janela abaixo mostra o que o Windows enxerga.", "WarnBrush");
        }
        SceneChanged();
        RefreshCaptureButton();
        OpenSourceSettings(item);
    }

    /// <summary>Escolha da placa, da resolução e do som dentro da cena.</summary>
    private void CardSceneEditor(StudioSceneItem item, StackPanel panel, Action rebuild)
    {
        panel.Children.Add(Muted("O jogo vem do console (PS5, Xbox, Switch) ou de outro PC pelo cabo HDMI. A imagem da placa vira o fundo desta cena.", 11.5));
        if (_ffmpegPath is null) { panel.Children.Add(Muted("O motor de vídeo ainda está sendo preparado. Abra de novo em alguns segundos.", 11.5)); return; }
        if (!_cardsSearched)
        {
            panel.Children.Add(Muted("Procurando as placas ligadas neste PC...", 12));
            _ = Dispatcher.InvokeAsync(async () => { await SearchCardsAsync(item.Card); rebuild(); });
            return;
        }

        // ---- placa
        var devices = CaptureDevices.Sort(_cardList);
        if (devices.Count == 0)
        {
            panel.Children.Add(Muted("Nenhum dispositivo de vídeo encontrado. Ligue a placa (USB ou PCIe), espere o Windows instalar e clique em Procurar de novo.", 12));
        }
        else
        {
            if (item.Card is null || devices.All(d => d.Name != item.Card))
            {
                item.Card = CaptureDevices.Guess(_cardList) ?? devices[0].Name;
                item.CardMode = null;
                _ = Dispatcher.InvokeAsync(async () => { await LoadCardModesAsync(item.Card!); _s.Save(); rebuild(); });
            }
            int selected = Math.Max(0, devices.ToList().FindIndex(d => d.Name == item.Card));
            panel.Children.Add(Field("Placa", Chips(devices.Select(d => $"{d.Name} ({d.KindText})").ToList(), selected, i =>
            {
                item.Card = devices[i].Name;
                item.CardMode = null;
                _s.Save();
                _ = Dispatcher.InvokeAsync(async () => { await LoadCardModesAsync(item.Card!); rebuild(); });
            }), 90));
            if (devices[selected].Kind != VideoDeviceKind.CaptureCard)
                panel.Children.Add(Muted("Esse aparelho não tem cara de placa de captura pelo nome. Se for a sua placa, pode usar assim mesmo.", 11));
        }

        // placa que o driver mostra mas não entrega vídeo
        foreach (string missing in CaptureDevices.MissingVideo(_driverCards, _cardList))
            panel.Children.Add(Muted($"O Windows mostra \"{missing}\", mas ela ainda não entrega vídeo para os programas. Instale o driver da placa no site do fabricante e clique em Procurar de novo.", 11));

        // ---- resolução: sem limite, até o que a placa entrega
        if (item.Card is { } card)
        {
            if (!_cardModeCache.TryGetValue(card, out var modes))
            {
                panel.Children.Add(Field("Resolução", Muted("Lendo as resoluções da placa...", 11.5), 90));
                _ = Dispatcher.InvokeAsync(async () => { await LoadCardModesAsync(card); rebuild(); });
            }
            else if (modes.Count == 0)
            {
                panel.Children.Add(Field("Resolução", Muted("A placa não informou as resoluções. O programa usa a que ela entregar.", 11.5), 90));
            }
            else
            {
                var labels = new List<string> { "Automática (a maior: " + CardModeChoice.Label(modes[0]) + ")" };
                labels.AddRange(modes.Select(CardModeChoice.Label));
                int chosen = item.CardMode is { } key ? Math.Max(0, modes.ToList().FindIndex(m => CardModeChoice.Key(m) == key) + 1) : 0;
                panel.Children.Add(Field("Resolução", Chips(labels, chosen, i =>
                {
                    item.CardMode = i == 0 ? null : CardModeChoice.Key(modes[i - 1]);
                    CameraSource.CardModes[card] = i == 0 ? modes[0] : modes[i - 1];
                    _s.Save();
                    UpdatePlan();
                    StopScreenFeed();   // a prévia reabre na resolução nova
                }), 90));
                panel.Children.Add(Muted("Até 4K (e acima, se a placa entregar). A live usa a resolução do modo escolhido; a gravação pode sair na resolução da placa.", 11));
                if (!CameraSource.CardModes.ContainsKey(card)) CameraSource.CardModes[card] = CardModeChoice.Find(modes, item.CardMode) ?? modes[0];
            }

            panel.Children.Add(CardStatusCard(card));
            BuildCardAudio(panel, card);
        }

        var again = SmallButton("Procurar de novo", (_, _) => { _cardsSearched = false; _cardModeCache.Clear(); rebuild(); });
        again.HorizontalAlignment = HorizontalAlignment.Left;
        again.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(again);
    }

    /// <summary>A placa de captura só abre em um programa por vez: a prévia solta a placa antes da live ou do ensaio abrir.</summary>
    private async Task ReleaseCardPreviewAsync(StudioConfig config)
    {
        static bool Exclusive(CaptureSource c) => c.Kind is SourceKind.CaptureCard or SourceKind.NetworkLink;   // a placa e a porta do MB Link abrem num programa só
        await EnsureLinkPairedAsync();
        bool card = Exclusive(config.Source) || (config.SceneCaptures?.Any(Exclusive) ?? false);
        if (!card || _screenFeed is null) return;
        StopScreenFeed();
        await Task.Delay(500);   // o Windows leva um instante para liberar o dispositivo
    }
}
