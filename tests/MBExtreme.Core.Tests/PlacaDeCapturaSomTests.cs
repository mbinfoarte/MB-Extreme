using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class PlacaDeCapturaSomTests
{
    private static readonly AudioDevice Mic = new("1", "Microfone (Realtek High Definition Audio)");
    private static readonly AudioDevice Hd60 = new("2", "Digital Audio Interface (HD60 X)");
    private static readonly AudioDevice Usb3 = new("3", "Digital Audio Interface (USB3.0 Capture)");
    private static readonly AudioDevice Avermedia = new("4", "Microfone (AVerMedia Live Gamer 4K)");

    [Theory]
    [InlineData("Elgato HD60 X", "2")]
    [InlineData("USB3.0 Capture", "3")]
    [InlineData("AVerMedia Live Gamer 4K", "4")]
    public void Acha_o_som_da_placa(string card, string id) =>
        Assert.Equal(id, CaptureCardAudio.Find(card, new[] { Mic, Hd60, Usb3, Avermedia })?.Id);

    [Fact]
    public void Nome_generico_nao_combina_com_nada()
    {
        Assert.Null(CaptureCardAudio.Find("USB Video", new[] { Mic, Hd60 }));
        Assert.Null(CaptureCardAudio.Find("Cam Link 4K", new[] { Mic }));
    }
}
