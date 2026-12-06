using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

/// <summary>Codificador do Windows como reserva e o motivo, em português, de cada codificador que falha no teste.</summary>
public class CodificadoresTests
{
    private static readonly EncoderOption Nvenc = new(VideoCodec.H264, EncoderKind.Nvenc, "h264_nvenc");
    private static readonly EncoderOption Mf = new(VideoCodec.H264, EncoderKind.MediaFoundation, "h264_mf");

    [Fact]
    public void Acha_o_do_Windows_na_lista()
    {
        var list = FfmpegCommand.ParseEncoders(" V....D h264_nvenc  NVIDIA\n V....D h264_mf  H264 via MediaFoundation\n V....D hevc_mf  HEVC via MediaFoundation");
        Assert.Contains(list, e => e.FfmpegName == "h264_mf" && e.Kind == EncoderKind.MediaFoundation);
        Assert.Contains(list, e => e.FfmpegName == "hevc_mf");
        Assert.Equal("H.264 · Windows (Media Foundation)", Mf.Title);
    }

    [Fact]
    public void Placa_na_frente_do_Windows_e_Windows_na_frente_do_processador()
    {
        var list = new[] { FfmpegCommand.Software, Mf, Nvenc };
        Assert.Equal(2, EncoderChoice.BestIndex(list));
        Assert.Equal(1, EncoderChoice.BestIndex(new[] { FfmpegCommand.Software, Mf }));
    }

    [Fact]
    public void Windows_usa_quadros_na_memoria_e_so_o_da_placa()
    {
        Assert.True(Mf.NeedsSystemFrames);
        Assert.False(Nvenc.NeedsSystemFrames);
        var probe = FfmpegCommand.ProbeArgs("h264_mf");
        Assert.Contains("-hw_encoding", probe);
        Assert.Equal("-", probe[^1]);
        Assert.DoesNotContain("-hw_encoding", FfmpegCommand.ProbeArgs("h264_nvenc"));
        Assert.Empty(StudioCommand.TenBitArgs(new EncoderOption(VideoCodec.Hevc, EncoderKind.MediaFoundation, "hevc_mf")));
        Assert.DoesNotContain("-profile:v", StudioCommand.SocialArgs(Mf));
        Assert.Contains("cbr", StudioCommand.LiveTuning(Mf));
        Assert.DoesNotContain("-preset", StudioCommand.QualityArgs(Mf, EncoderQuality.Balanced));
    }

    [Theory]
    [InlineData("[h264_nvenc @ 0x1] Driver does not support the required nvenc API version. Required: 13.0 Found: 12.1", EncoderProblem.OldDriver)]
    [InlineData("[h264_nvenc @ 0x1] The minimum required Nvidia driver for nvenc is 570.0 or newer", EncoderProblem.OldDriver)]
    [InlineData("[av1_nvenc @ 0x1] OpenEncodeSessionEx failed: unsupported device (2): (no details)", EncoderProblem.NoHardware)]
    [InlineData("[h264_amf @ 0x1] DLL amfrt64.dll failed to open", EncoderProblem.NoHardware)]
    [InlineData("[h264_qsv @ 0x1] Error creating a MFX session: -9.", EncoderProblem.NoHardware)]
    [InlineData("[h264_nvenc @ 0x1] OpenEncodeSessionEx failed: out of memory (10): (no details)", EncoderProblem.Busy)]
    [InlineData("Conversion failed!", EncoderProblem.Other)]
    public void Motivo_da_falha(string message, EncoderProblem expected) => Assert.Equal(expected, EncoderDiagnosis.Classify(1, message, false));

    [Fact]
    public void Textos_e_resumo()
    {
        Assert.Equal(EncoderProblem.None, EncoderDiagnosis.Classify(0, "", false));
        Assert.Equal(EncoderProblem.NoAnswer, EncoderDiagnosis.Classify(null, "", true));
        Assert.Contains("driver de vídeo da NVIDIA está antigo", EncoderDiagnosis.Text(Nvenc, EncoderProblem.OldDriver));
        Assert.Contains("não grava em AV1", EncoderDiagnosis.Text(new EncoderOption(VideoCodec.Av1, EncoderKind.Amf, "av1_amf"), EncoderProblem.NoHardware));
        Assert.Equal("linha final", EncoderDiagnosis.LastLine("a\r\nlinha final\r\n\r\n"));

        var oldDriverWithWindows = new[]
        {
            new EncoderTestResult(Nvenc, EncoderProblem.OldDriver, "x"),
            new EncoderTestResult(Mf, EncoderProblem.None, ""),
            new EncoderTestResult(FfmpegCommand.Software, EncoderProblem.None, ""),
        };
        Assert.StartsWith("O codificador da placa recusou", EncoderDiagnosis.Summary(oldDriverWithWindows));
        Assert.Contains("Atualize o driver", EncoderDiagnosis.Summary(oldDriverWithWindows));
        Assert.Equal("1 codificador(es) da placa de vídeo prontos.", EncoderDiagnosis.Summary(new[] { new EncoderTestResult(Nvenc, EncoderProblem.None, "") }));
        Assert.StartsWith("O driver de vídeo está antigo", EncoderDiagnosis.Summary(new[] { new EncoderTestResult(Nvenc, EncoderProblem.OldDriver, "") }));
    }
}
