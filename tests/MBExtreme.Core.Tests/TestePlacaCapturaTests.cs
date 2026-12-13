using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class TestePlacaCapturaTests
{
    [Fact]
    public void QuadrosSuficientesDaOk()
    {
        var r = CaptureCardCheck.Analyze("frame=   60 fps=30\rframe=  178 fps=59 q=-0.0 Lsize=N/A", 60, 3);
        Assert.True(r.Ok);
        Assert.Equal(59.3, r.MeasuredFps);
    }

    [Fact]
    public void PoucosQuadrosAvisaUsb2()
    {
        var r = CaptureCardCheck.Analyze("frame=   90 fps=30", 60, 3);
        Assert.False(r.Ok);
        Assert.Contains("USB 2.0", r.Message);
        Assert.Equal(30, r.MeasuredFps);
    }

    [Fact]
    public void PlacaOcupada()
    {
        var r = CaptureCardCheck.Analyze("[dshow @ 0x1] Could not run graph (sometimes caused by a device already in use by other application)", 60);
        Assert.True(r.Busy);
        Assert.Contains("OBS", r.Message);
    }

    [Fact]
    public void PlacaNaoEncontrada() => Assert.True(CaptureCardCheck.Analyze("Could not find video device with name [X]", 60).NotFound);

    [Fact]
    public void SemImagem()
    {
        var r = CaptureCardCheck.Analyze("Input #0, dshow, from 'video=X'", 60);
        Assert.False(r.Ok);
        Assert.Equal(0, r.MeasuredFps);
        Assert.Contains("HDMI", r.Message);
    }

    [Fact]
    public void SemModoConhecidoNaoCobraQuadros() => Assert.True(CaptureCardCheck.Analyze("frame=   20", 0, 3).Ok);

    [Fact]
    public void ResumoDoCartao()
    {
        var mode = new CameraMode(1920, 1080, 60, null, "yuyv422");
        Assert.Equal("Elgato HD60 X · 1920×1080 · 60 fps · som ok", CaptureCardCheck.Summary("Elgato HD60 X", mode, true));
        Assert.Equal("Placa · sem som", CaptureCardCheck.Summary("Placa", null, false));
    }

    [Fact]
    public void ArgumentosTerminamSozinhos()
    {
        var args = CaptureCardCheck.ProbeArgs("Placa X");
        Assert.Contains("-t", args);
        Assert.Contains("video=Placa X", args);
        Assert.Equal("-", args[^1]);
    }
}
