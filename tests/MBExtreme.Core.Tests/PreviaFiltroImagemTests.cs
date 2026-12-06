using MBExtreme.Core.Recording;
using Xunit;

namespace MBExtreme.Core.Tests;

public class PreviaFiltroImagemTests
{
    private static byte[] Pixel(byte b, byte g, byte r) => new[] { b, g, r, (byte)255 };

    [Fact]
    public void OriginalNaoMudaNada()
    {
        var scene = ImageFilterPreview.SampleScene(32, 18);
        Assert.Equal(scene, ImageFilterPreview.Apply(scene, 32, 18, ImageFilter.None));
    }

    [Fact]
    public void BrilhoClareia()
    {
        var after = ImageFilterPreview.Apply(Pixel(100, 100, 100), 1, 1, new ImageFilter(Brightness: 0.1));
        Assert.True(after[0] > 100 && after[1] > 100 && after[2] > 100);
    }

    [Fact]
    public void SemCorViraCinza()
    {
        var after = ImageFilterPreview.Apply(Pixel(30, 60, 200), 1, 1, new ImageFilter(Saturation: 0));
        Assert.InRange(Math.Abs(after[0] - after[2]), 0, 1);
        Assert.InRange(Math.Abs(after[1] - after[2]), 0, 1);
    }

    [Fact]
    public void VinhetaEscureceSoOsCantos()
    {
        var scene = new byte[9 * 9 * 4];
        Array.Fill(scene, (byte)200);
        var after = ImageFilterPreview.Apply(scene, 9, 9, new ImageFilter(Vignette: 3));
        int center = (4 * 9 + 4) * 4;
        Assert.Equal(200, after[center]);
        Assert.True(after[0] < 120);
    }

    [Fact]
    public void ImagemNaoEAlterada()
    {
        var before = Pixel(10, 20, 30);
        ImageFilterPreview.Apply(before, 1, 1, new ImageFilter(Brightness: 0.2));
        Assert.Equal(Pixel(10, 20, 30), before);
    }

    [Fact]
    public void TamanhoErradoAvisa()
    {
        Assert.Throws<ArgumentException>(() => ImageFilterPreview.Apply(new byte[4], 2, 2, ImageFilter.None));
    }
}
