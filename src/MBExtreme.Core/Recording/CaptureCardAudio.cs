using System.Text.RegularExpressions;

namespace MBExtreme.Core.Recording;

/// <summary>
/// Acha o som da placa de captura: no Windows, a placa aparece duas vezes, como vídeo ("Elgato HD60 X") e como um microfone
/// ("Digital Audio Interface (HD60 X)"). Compara as palavras do nome, sem contar as genéricas (USB, Video, Audio, Capture...).
/// </summary>
public static class CaptureCardAudio
{
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "usb", "video", "audio", "capture", "device", "digital", "interface", "hd", "the", "de", "da", "do", "input", "line", "in",
        "microfone", "microphone", "mic", "high", "definition", "realtek", "array", "speakers", "headset", "stream", "streaming", "game",
    };

    private static readonly Regex Word = new(@"[\p{L}\p{N}.]+", RegexOptions.Compiled);

    /// <summary>Palavras que identificam o aparelho (marca e modelo).</summary>
    public static IReadOnlyList<string> Tokens(string name) =>
        Word.Matches(name).Select(m => m.Value.Trim('.').ToLowerInvariant())
            .Where(t => t.Length >= 2 && !Generic.Contains(t)).Distinct().ToList();

    /// <summary>O dispositivo de som que mais combina com o nome da placa, ou null se nenhum combina.</summary>
    public static AudioDevice? Find(string cardName, IEnumerable<AudioDevice> inputs)
    {
        var card = Tokens(cardName);
        if (card.Count == 0) return null;
        return inputs
            .Select(d => (Device: d, Score: Tokens(d.Name).Count(t => card.Contains(t))))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Select(x => x.Device)
            .FirstOrDefault();
    }
}
