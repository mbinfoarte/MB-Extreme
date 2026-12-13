using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class PlacaDeCapturaDeteccaoTests
{
    [Theory]
    [InlineData("Elgato HD60 X")]
    [InlineData("Game Capture 4K60 Pro MK.2")]
    [InlineData("AVerMedia HD Capture GC573 1")]
    [InlineData("Live Gamer ULTRA-Video")]
    [InlineData("USB3.0 Capture")]
    [InlineData("USB Video")]
    [InlineData("Cam Link 4K")]
    [InlineData("00 Pro Capture HDMI 4K+")]
    [InlineData("Razer Ripsaw HD")]
    [InlineData("Blackmagic WDM Capture")]
    public void Placas_de_qualquer_marca(string name) => Assert.Equal(VideoDeviceKind.CaptureCard, CaptureDevices.Classify(name));

    [Theory]
    [InlineData("HD Pro Webcam C920", VideoDeviceKind.Webcam)]
    [InlineData("Integrated Camera", VideoDeviceKind.Webcam)]
    [InlineData("OBS Virtual Camera", VideoDeviceKind.Virtual)]
    [InlineData("NVIDIA Broadcast", VideoDeviceKind.Virtual)]
    public void Webcams_e_virtuais_nao_sao_placa(string name, VideoDeviceKind kind) => Assert.Equal(kind, CaptureDevices.Classify(name));

    [Fact]
    public void Placa_vem_primeiro_e_e_escolhida_sozinha()
    {
        var names = new[] { "HD Pro Webcam C920", "OBS Virtual Camera", "USB3.0 Capture" };
        Assert.Equal("USB3.0 Capture", CaptureDevices.Sort(names)[0].Name);
        Assert.Equal("USB3.0 Capture", CaptureDevices.Guess(names));
        Assert.Null(CaptureDevices.Guess(new[] { "Integrated Camera" }));
    }

    [Fact]
    public void Lista_do_ffmpeg_aceita_dispositivo_com_som_e_imagem()
    {
        string text = "[dshow @ 0] \"USB3.0 Capture\" (video)\n[dshow @ 0] \"Elgato Game Capture HD\" (audio, video)\n[dshow @ 0] \"Microfone\" (audio)";
        Assert.Equal(new[] { "USB3.0 Capture", "Elgato Game Capture HD" }, FfmpegRecorder.ParseCameras(text));
    }

    [Fact]
    public void Avisa_placa_no_driver_sem_video()
    {
        var missing = CaptureDevices.MissingVideo(new[] { "AVerMedia Live Gamer 4K", "Elgato HD60 X" }, new[] { "Elgato HD60 X" });
        Assert.Equal(new[] { "AVerMedia Live Gamer 4K" }, missing);
    }

    [Fact]
    public void Resolucoes_sem_limite_da_maior_para_a_menor()
    {
        var modes = new[]
        {
            new CameraMode(1920, 1080, 60, null, "nv12"), new CameraMode(3840, 2160, 60, null, "nv12"), new CameraMode(3840, 2160, 60, "mjpeg", null),
            new CameraMode(1280, 720, 120, null, "yuyv422"),
        };
        var options = CardModeChoice.Options(modes);
        Assert.Equal("3840x2160@60", CardModeChoice.Key(options[0]));
        Assert.Null(options[0].Codec);   // formato cru antes do MJPEG
        Assert.Equal(3, options.Count);
        Assert.Contains("(4K)", CardModeChoice.Label(options[0]));
        Assert.Equal(3840, CameraModes.PickCard(modes)!.Width);
        Assert.Equal(1280, CardModeChoice.Find(modes, "1280x720@120")!.Width);
    }
}
