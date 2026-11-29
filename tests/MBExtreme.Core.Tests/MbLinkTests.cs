using System.Net;
using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

/// <summary>MB Link: aviso na rede, código de pareamento, endereços do FFmpeg, o comando dos dois PCs e o pareamento de verdade (localhost).</summary>
public class MbLinkTests
{
    [Fact]
    public void Aviso_vai_e_volta()
    {
        var b = new MbLinkBeacon("PC-GAMER", 1920, 1080, 60, "hevc");
        Assert.Equal(b, MbLink.Decode(MbLink.Encode(b)));
    }

    [Theory]
    [InlineData("{\"m\":\"outro\",\"v\":1,\"n\":\"x\",\"w\":1920,\"h\":1080,\"f\":60,\"c\":\"hevc\"}")]
    [InlineData("{\"m\":\"mbx-link\",\"v\":1,\"n\":\"x\",\"w\":99999,\"h\":1080,\"f\":60,\"c\":\"hevc\"}")]
    [InlineData("{\"m\":\"mbx-link\",\"v\":1,\"n\":\"x\",\"w\":1920,\"h\":1080,\"f\":60,\"c\":\"rm -rf\"}")]
    [InlineData("isso não é json")]
    public void Aviso_estranho_e_ignorado(string json) => Assert.Null(MbLink.Decode(System.Text.Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Nome_sem_caracteres_perigosos() => Assert.Equal("PC GAMER rm", MbLink.Clean("PC \"GAMER\"; rm|"));

    [Fact]
    public void Codigo_tem_6_numeros_e_compara_certo()
    {
        string code = MbLink.NewCode();
        Assert.Matches("^[0-9]{6}$", code);
        Assert.True(MbLink.CodeMatches("482913", "482 913"));
        Assert.False(MbLink.CodeMatches("482913", "482914"));
        Assert.False(MbLink.CodeMatches("482913", ""));
        Assert.Equal("482 913", MbLink.ShowCode("482913"));
    }

    [Fact]
    public void Trava_depois_de_5_erros()
    {
        var g = new PairGuard();
        var ip = IPAddress.Parse("192.168.0.20");
        var t = DateTime.UtcNow;
        for (int i = 0; i < 4; i++) g.Fail(ip, t);
        Assert.False(g.Locked(ip, t));
        g.Fail(ip, t);
        Assert.True(g.Locked(ip, t));
        Assert.False(g.Locked(ip, t + PairGuard.Lock + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Enderecos_so_da_rede_local()
    {
        Assert.True(MbLink.IsLinkOutput(MbLink.OutputUrl(IPAddress.Parse("192.168.0.20"))));
        Assert.False(MbLink.IsLinkOutput("udp://8.8.8.8:47263"));
        Assert.False(MbLink.IsLinkOutput("udp://192.168.0.20:47263|rm"));
        Assert.True(MbLink.IsLinkInput(MbLink.InputUrl(IPAddress.Parse("192.168.0.10"))));
        Assert.Contains("sources=192.168.0.10", MbLink.InputUrl(IPAddress.Parse("192.168.0.10")));
    }

    private static StudioRequest Pc1() => new()
    {
        Source = new CaptureSource(SourceKind.Monitor, 0, new PixelRect(0, 0, 1920, 1080), "Tela 1"),
        OutputWidth = 1920, OutputHeight = 1080, Fps = 60, BitrateMbps = 40, WorkingDirectory = "/tmp/x",
        Encoder = new EncoderOption(VideoCodec.Hevc, EncoderKind.Nvenc, "hevc_nvenc"),
        LinkOutput = MbLink.OutputUrl(IPAddress.Parse("192.168.0.20")),
    };

    [Fact]
    public void PC1_manda_em_mpegts_ao_vivo_com_taxa_constante()
    {
        string cmd = string.Join(" ", StudioCommand.Build(Pc1()));
        Assert.Contains("[f=mpegts:mpegts_flags=+resend_headers:onfail=ignore]udp://192.168.0.20:47263?pkt_size=1316", cmd);
        Assert.Contains("-b:v 40M -maxrate 40M -bufsize 40M", cmd);   // sem o teto de 8 Mbps das plataformas
        Assert.Contains("-force_key_frames", cmd);
        Assert.Contains("-rc cbr", cmd);
    }

    [Fact]
    public void PC2_recebe_e_mistura_o_som_que_vem_junto()
    {
        var src = new CaptureSource(SourceKind.NetworkLink, 0, new PixelRect(0, 0, 1920, 1080), "PC na rede: PC-GAMER", MbLink.InputUrl(IPAddress.Parse("192.168.0.10")));
        var r = new StudioRequest
        {
            Source = src, OutputWidth = 1920, OutputHeight = 1080, Fps = 60, BitrateMbps = 6, WorkingDirectory = "/tmp/x",
            Encoder = new EncoderOption(VideoCodec.H264, EncoderKind.Nvenc, "h264_nvenc"), RecordFile = "g.mkv",
            Audio = new AudioSetup(@"\\.\pipe\mbx-audio-x"),
        };
        var args = StudioCommand.Build(r);
        string cmd = string.Join(" ", args);
        Assert.Contains("-f mpegts -i udp://0.0.0.0:47263?sources=192.168.0.10", cmd);
        Assert.Equal(0, StudioCommand.LinkInputIndex(args));
        Assert.Contains("[0:a]aresample", cmd);
        Assert.Contains("amix=inputs=2", cmd);
        string noMix = string.Join(" ", StudioCommand.Build(r with { Audio = null }));
        Assert.Contains("-map 0:a?", noMix);
    }

    [Fact]
    public async Task Pareamento_de_verdade_no_localhost()
    {
        using var host = new MbLinkHost("PC-GAMER", "482913", () => new MbLinkBeacon("PC-GAMER", 1920, 1080, 60, "hevc"));
        IPAddress? paired = null;
        host.Paired += (ip, _) => paired = ip;
        host.Start(pairPort: 0, beacon: false);
        var wrong = await MbLinkFinder.PairAsync(IPAddress.Loopback, "111111", "PC-LIVE", host.Port);
        Assert.False(wrong.Ok);
        Assert.Null(paired);
        var ok = await MbLinkFinder.PairAsync(IPAddress.Loopback, "482 913", "PC-LIVE", host.Port);
        Assert.True(ok.Ok);
        Assert.Equal(1920, ok.Width);
        for (int i = 0; i < 20 && paired is null; i++) await Task.Delay(25);
        Assert.Equal(IPAddress.Loopback, paired);
    }
}
