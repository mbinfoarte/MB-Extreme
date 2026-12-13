using System.Globalization;
using System.Text.RegularExpressions;

namespace MBExtreme.Core.Recording;

/// <summary>Um modo da câmera: tamanho, quadros por segundo e formato (MJPEG comprimido ou imagem crua, como YUY2 e NV12).</summary>
public sealed record CameraMode(int Width, int Height, double MaxFps, string? Codec, string? PixelFormat)
{
    public bool IsMjpeg => string.Equals(Codec, "mjpeg", StringComparison.OrdinalIgnoreCase);

    /// <summary>Quadros pedidos à câmera: até 30 (mais que isso só pesa; a câmera fica num canto da tela).</summary>
    public int RequestFps => (int)Math.Clamp(Math.Floor(MaxFps + 0.01), 5, 30);

    public string Title => $"{Width}×{Height} · {RequestFps} fps · {(IsMjpeg ? "MJPEG" : PixelFormat ?? Codec ?? "?")}";

    public string[] InputArgs() => InputArgs(RequestFps);

    /// <summary>Placa de captura como tela principal: até 60 quadros (jogo do outro PC).</summary>
    public int CardFps => (int)Math.Clamp(Math.Floor(MaxFps + 0.01), 5, 240);

    public string CardTitle => $"{Width}×{Height} · {CardFps} fps";

    public string[] InputArgs(int fps)
    {
        var args = new List<string> { "-video_size", $"{Width}x{Height}", "-framerate", fps.ToString(CultureInfo.InvariantCulture) };
        if (Codec is { Length: > 0 }) args.AddRange(new[] { "-vcodec", Codec });
        else if (PixelFormat is { Length: > 0 }) args.AddRange(new[] { "-pixel_format", PixelFormat });
        return args.ToArray();
    }
}

/// <summary>Lê os modos que a câmera anuncia ("ffmpeg -f dshow -list_options true") e escolhe o mais leve que ainda fica bonito.</summary>
public static class CameraModes
{
    private static readonly Regex Line = new(
        @"(?:vcodec=(?<codec>\S+)|pixel_format=(?<pix>\S+))\s+min\s+s=(?<w1>\d+)x(?<h1>\d+)\s+fps=(?<f1>[\d.]+)\s+max\s+s=(?<w2>\d+)x(?<h2>\d+)\s+fps=(?<f2>[\d.]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Só o primeiro pino de vídeo (o "Capture"): alguns aparelhos listam um segundo pino de foto ou prévia com outros modos.</summary>
    public static IReadOnlyList<CameraMode> Parse(string text)
    {
        var modes = new List<CameraMode>();
        int pins = 0;
        foreach (string raw in text.Split('\n'))
        {
            if (raw.Contains("Pin \"", StringComparison.Ordinal) && ++pins > 1) break;
            var m = Line.Match(raw);
            if (!m.Success) continue;
            int w = int.Parse(m.Groups["w2"].Value, CultureInfo.InvariantCulture);
            int h = int.Parse(m.Groups["h2"].Value, CultureInfo.InvariantCulture);
            if (!double.TryParse(m.Groups["f2"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double fps)) continue;
            string? codec = m.Groups["codec"].Success ? m.Groups["codec"].Value : null;
            string? pix = m.Groups["pix"].Success ? m.Groups["pix"].Value : null;
            var mode = new CameraMode(w, h, fps, codec, pix);
            if (w >= 160 && h >= 120 && !modes.Contains(mode)) modes.Add(mode);
        }
        return modes;
    }

    /// <summary>
    /// O melhor modo da câmera: pelo menos 24 quadros, altura perto de <paramref name="targetHeight"/> (sem passar dele; até 4K),
    /// imagem crua quando ela aguenta esse tamanho (não precisa descomprimir) e MJPEG senão. H.264 e outros formatos ficam por último.
    /// Com o alvo em 2160 (qualidade máxima), fica com o maior tamanho que a câmera entrega a pelo menos 24 quadros.
    /// </summary>
    public static CameraMode? Pick(IReadOnlyList<CameraMode> modes, int targetHeight = 720)
    {
        targetHeight = Math.Clamp(targetHeight, 240, CameraRelayPlan.MaxHeight);
        return modes
            .Where(m => m.Height <= targetHeight)
            .OrderByDescending(m => m.MaxFps >= 23.9)                                // movimento suave primeiro
            .ThenBy(m => m.Height >= targetHeight ? m.Height - targetHeight : (targetHeight - m.Height) * 3)   // perto do alvo; menor que o alvo pesa mais
            .ThenBy(m => m.Codec is null ? 0 : m.IsMjpeg ? 1 : 2)                     // cru > MJPEG > outros
            .ThenBy(m => Math.Abs(Math.Min(m.MaxFps, 30) - 30))
            .FirstOrDefault();
    }

    /// <summary>
    /// Melhor modo de uma placa de captura usada como tela principal: o maior tamanho até <paramref name="maxHeight"/>, depois o maior
    /// número de quadros (até 60), imagem crua antes de MJPEG.
    /// </summary>
    public static CameraMode? PickCard(IReadOnlyList<CameraMode> modes, int maxHeight = 4320) =>
        modes.Where(m => m.Height <= Math.Clamp(maxHeight, 480, 4320))
             .OrderByDescending(m => m.Height)
             .ThenByDescending(m => Math.Min(m.MaxFps, 60.5))
             .ThenBy(m => m.Codec is null ? 0 : m.IsMjpeg ? 1 : 2)
             .FirstOrDefault();
}

/// <summary>As resoluções da placa para o usuário escolher: uma linha por tamanho e quadros, da maior para a menor, sem limite (até o que a placa entrega).</summary>
public static class CardModeChoice
{
    public static string Key(CameraMode m) => $"{m.Width}x{m.Height}@{m.CardFps}";

    public static string Label(CameraMode m) => $"{m.Width}×{m.Height} · {m.CardFps} fps" + (m.Height >= 2160 ? " (4K)" : m.Height >= 1440 ? " (2K)" : m.Height >= 1080 ? " (Full HD)" : "");

    /// <summary>Um modo por tamanho e quadros (o melhor formato de cada), da maior imagem para a menor.</summary>
    public static IReadOnlyList<CameraMode> Options(IReadOnlyList<CameraMode> modes) =>
        modes.GroupBy(Key)
             .Select(g => g.OrderBy(m => m.Codec is null ? 0 : m.IsMjpeg ? 1 : 2).First())
             .OrderByDescending(m => m.Height).ThenByDescending(m => m.Width).ThenByDescending(m => m.CardFps)
             .ToList();

    public static CameraMode? Find(IReadOnlyList<CameraMode> modes, string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : Options(modes).FirstOrDefault(m => Key(m) == key);
}
