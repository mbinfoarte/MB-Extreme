using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class AtrasoSomPlacaTests
{
    [Fact]
    public void SemAtrasoNaoPoeSilencio() => Assert.Equal(0, AudioDelay.SilenceBytes(192000, 4, 0));

    [Fact]
    public void CemMsEmQuarentaEOitoKhzEstereo() => Assert.Equal(19200, AudioDelay.SilenceBytes(192000, 4, 100));

    [Fact]
    public void ArredondaParaQuadroInteiro()
    {
        // 44,1 kHz, 16 bits, estéreo: 176400 bytes/s; 33 ms = 5821,2 bytes -> 5820 (múltiplo de 4)
        int bytes = AudioDelay.SilenceBytes(176400, 4, 33);
        Assert.Equal(0, bytes % 4);
        Assert.Equal(5820, bytes);
    }

    [Fact]
    public void LimitaAoMaximo() => Assert.Equal(AudioDelay.SilenceBytes(192000, 4, AudioDelay.MaxMs), AudioDelay.SilenceBytes(192000, 4, 5000));

    [Fact]
    public void FormatoInvalidoNaoQuebra() => Assert.Equal(0, AudioDelay.SilenceBytes(0, 0, 100));

    [Fact]
    public void TextoDoBotao()
    {
        Assert.Equal("Sem atraso", AudioDelay.Label(0));
        Assert.Equal("150 ms", AudioDelay.Label(150));
    }
}
