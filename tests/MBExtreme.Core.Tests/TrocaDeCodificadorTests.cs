using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class TrocaDeCodificadorTests
{
    private static readonly EncoderOption NvH264 = new(VideoCodec.H264, EncoderKind.Nvenc, "h264_nvenc");
    private static readonly EncoderOption NvAv1 = new(VideoCodec.Av1, EncoderKind.Nvenc, "av1_nvenc");
    private static readonly EncoderOption MfH264 = new(VideoCodec.H264, EncoderKind.MediaFoundation, "h264_mf");
    private static readonly EncoderOption X264 = new(VideoCodec.H264, EncoderKind.Software, "libx264");
    private static readonly EncoderOption AmfHevc = new(VideoCodec.Hevc, EncoderKind.Amf, "hevc_amf");

    [Fact]
    public void ErroDoNvencEhDoCodificador()
    {
        var lines = new[] { "frame= 100 fps=60", "[h264_nvenc @ 000001] Failed locking bitstream buffer: generic error (20)" };
        Assert.True(EncoderFallback.LooksLikeEncoderCrash(lines, NvH264));
    }

    [Fact]
    public void QuedaDaInternetNaoEhDoCodificador()
    {
        var lines = new[] { "[flv @ 0001] Failed to update header with correct duration.", "rtmp://... : Connection reset by peer" };
        Assert.False(EncoderFallback.LooksLikeEncoderCrash(lines, NvH264));
    }

    [Fact]
    public void PassaParaOWindowsAntesDoProcessador()
    {
        var next = EncoderFallback.Next(NvH264, new[] { X264, MfH264, NvH264 }, Array.Empty<string>());
        Assert.Equal(MfH264, next);
    }

    [Fact]
    public void Av1VoltaParaH264()
    {
        var next = EncoderFallback.Next(NvAv1, new[] { NvAv1, NvH264, AmfHevc }, Array.Empty<string>());
        Assert.Equal(NvH264, next);
    }

    [Fact]
    public void PulaOsQueJaFalharam()
    {
        var next = EncoderFallback.Next(NvH264, new[] { NvH264, MfH264, X264 }, new[] { "h264_mf" });
        Assert.Equal(X264, next);
    }

    [Fact]
    public void SemOutroNaoTroca()
    {
        Assert.Null(EncoderFallback.Next(NvH264, new[] { NvH264 }, Array.Empty<string>()));
    }

    [Fact]
    public void AvisoFalaDoProcessador()
    {
        Assert.Contains("processador", EncoderFallback.Notice(NvH264, X264));
        Assert.DoesNotContain("processador", EncoderFallback.Notice(NvH264, MfH264));
    }
}
