namespace MBExtreme.Core.Recording;

/// <summary>
/// Prévia aproximada do filtro de imagem, feita no próprio programa sobre uma imagem pequena (BGRA), para o "antes e depois" e as miniaturas dos estilos.
/// Segue as mesmas contas do filtro eq do FFmpeg (brilho, contraste, cores, gama) e a vinheta; nitidez e chiado só aparecem no vídeo de verdade.
/// </summary>
public static class ImageFilterPreview
{
    /// <summary>Devolve uma cópia da imagem com o filtro aplicado. A imagem original não muda.</summary>
    public static byte[] Apply(byte[] bgra, int width, int height, ImageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(bgra);
        ArgumentNullException.ThrowIfNull(filter);
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4) throw new ArgumentException("Tamanho da imagem não confere.", nameof(bgra));
        var f = filter.Clamped();
        var result = (byte[])bgra.Clone();
        bool color = Math.Abs(f.Brightness) >= 0.005 || Math.Abs(f.Contrast - 1) >= 0.005 || Math.Abs(f.Saturation - 1) >= 0.005 || Math.Abs(f.Gamma - 1) >= 0.005;
        if (!color && f.Vignette <= 0) return result;

        // tabela do brilho (luma): contraste em volta do meio, depois brilho, depois gama, como o eq do FFmpeg
        var lut = new double[256];
        for (int i = 0; i < 256; i++)
        {
            double v = i / 255.0;
            v = (v - 0.5) * f.Contrast + 0.5 + f.Brightness;
            v = Math.Clamp(v, 0, 1);
            v = Math.Pow(v, 1 / f.Gamma);
            lut[i] = v * 255;
        }

        double cx = (width - 1) / 2.0, cy = (height - 1) / 2.0;
        double maxR = Math.Sqrt(cx * cx + cy * cy);
        double strength = f.Vignette switch { 1 => 0.25, 2 => 0.45, 3 => 0.65, _ => 0 };

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int p = (y * width + x) * 4;
                double b = bgra[p], g = bgra[p + 1], r = bgra[p + 2];
                // BT.601, o mesmo do yuv420p usado no vídeo
                double luma = 0.299 * r + 0.587 * g + 0.114 * b;
                double cb = b - luma, cr = r - luma;
                double newLuma = lut[(int)Math.Clamp(Math.Round(luma), 0, 255)];
                double nb = newLuma + cb * f.Saturation;
                double nr = newLuma + cr * f.Saturation;
                double ng = (newLuma - 0.299 * nr - 0.114 * nb) / 0.587;
                if (strength > 0)
                {
                    double dx = x - cx, dy = y - cy;
                    double d = Math.Sqrt(dx * dx + dy * dy) / maxR;
                    double k = 1 - strength * d * d;
                    nb *= k; ng *= k; nr *= k;
                }
                result[p] = ToByte(nb);
                result[p + 1] = ToByte(ng);
                result[p + 2] = ToByte(nr);
            }
        }
        return result;
    }

    /// <summary>Cena de exemplo (céu, sol, morros e pista) para quando ainda não há imagem da captura.</summary>
    public static byte[] SampleScene(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        var data = new byte[width * height * 4];
        double sunX = width * 0.72, sunY = height * 0.3, sunR = height * 0.12;
        for (int y = 0; y < height; y++)
        {
            double t = y / (double)height;
            for (int x = 0; x < width; x++)
            {
                double s = x / (double)width;
                double hill = 0.55 + 0.08 * Math.Sin(s * 6.3) + 0.04 * Math.Sin(s * 17);
                (double r, double g, double b) c;
                if (t < hill)
                {
                    c = (60 + 120 * t, 110 + 110 * t, 200 - 40 * t);   // céu
                    double dx = x - sunX, dy = y - sunY;
                    if (dx * dx + dy * dy < sunR * sunR) c = (255, 214, 90);
                }
                else if (Math.Abs(s - 0.5) < (t - hill) * 0.9) c = (70, 70, 78);   // pista
                else c = (40 + 30 * s, 120 - 40 * t, 50);   // grama
                int p = (y * width + x) * 4;
                data[p] = ToByte(c.b);
                data[p + 1] = ToByte(c.g);
                data[p + 2] = ToByte(c.r);
                data[p + 3] = 255;
            }
        }
        return data;
    }

    private static byte ToByte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
}
