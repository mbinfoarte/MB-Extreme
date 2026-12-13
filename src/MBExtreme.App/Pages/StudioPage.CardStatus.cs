using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Recording;

namespace MBExtreme.UI.Pages;

/// <summary>Cartão da placa de captura: nome, modo, som e o botão "Testar a placa" (com aviso de placa ocupada e de USB 2.0).</summary>
public sealed partial class StudioPage
{
    private Border CardStatusCard(string card)
    {
        CameraSource.CardModes.TryGetValue(card, out var mode);
        bool sound = _s.StudioCardAudio && _s.StudioCardAudioId is { Length: > 0 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = CaptureCardCheck.Summary(card, mode, sound),
            FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
        });
        var result = Muted("Teste rápido: abre a placa por " + CaptureCardCheck.Seconds + " segundos e conta os quadros que chegam.", 11);
        result.Margin = new Thickness(0, 4, 0, 6);
        panel.Children.Add(result);

        Button? test = null;
        test = SmallButton("Testar a placa", async (_, _) =>
        {
            if (_ffmpegPath is not { } ffmpeg) { result.Text = "O motor de vídeo ainda está sendo preparado. Tente de novo em alguns segundos."; return; }
            if (_studio.IsRunning) { result.Text = "Pare a gravação ou a live antes de testar: a placa só abre em um programa por vez."; return; }
            test!.IsEnabled = false;
            result.Foreground = Brush("MutedBrush");
            result.Text = "Testando...";
            if (_screenFeed is not null) { StopScreenFeed(); await Task.Delay(500); }   // a prévia solta a placa
            var r = await Task.Run(() => FfmpegRecorder.TestCard(ffmpeg, card));
            result.Text = r.Message;
            result.Foreground = Brush(r.Ok ? "OkBrush" : "WarnBrush");
            test.IsEnabled = true;
        });
        test.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(test);

        var border = CardOf(panel);
        border.Margin = new Thickness(0, 8, 0, 4);
        return border;
    }

    /// <summary>Atraso do som da placa: quando o som chega antes da imagem.</summary>
    private void BuildCardAudioDelay(Panel target)
    {
        target.Children.Add(new TextBlock { Text = "Atraso do som da placa", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
        int current = Array.IndexOf(AudioDelay.Choices, AudioDelay.Clamp(_s.StudioCardAudioDelayMs));
        if (current < 0) current = 0;
        target.Children.Add(Chips(AudioDelay.Choices.Select(AudioDelay.Label).ToList(), current, i =>
        {
            _s.StudioCardAudioDelayMs = AudioDelay.Choices[i];
            _s.Save();
        }));
        target.Children.Add(Muted("Se a voz ou o tiro saem antes da imagem, aumente aos poucos. Vale a partir da próxima gravação ou live.", 11));
    }
}
