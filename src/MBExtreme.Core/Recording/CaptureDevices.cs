using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace MBExtreme.Core.Recording;

public enum VideoDeviceKind { CaptureCard, Webcam, Virtual, Other }

/// <summary>Um dispositivo de vídeo do Windows, com o tipo provável (placa de captura, webcam, câmera virtual ou outro).</summary>
public sealed record VideoDevice(string Name, VideoDeviceKind Kind)
{
    public string KindText => Kind switch
    {
        VideoDeviceKind.CaptureCard => "placa de captura",
        VideoDeviceKind.Webcam => "webcam",
        VideoDeviceKind.Virtual => "câmera virtual",
        _ => "vídeo",
    };
}

/// <summary>
/// Separa as placas de captura das webcams pelo nome que o driver dá ao aparelho, de qualquer marca (Elgato, AVerMedia, Magewell,
/// Razer, EVGA, Genki, Ezcap, MiraBox, as genéricas "USB3.0 Capture" / "USB Video" com chip MacroSilicon e outras). Na dúvida, o
/// aparelho fica na lista como "vídeo" e o usuário escolhe.
/// </summary>
public static class CaptureDevices
{
    private static readonly Regex Card = new(
        @"capture|captura|hdmi|elgato|game ?capture|avermedia|live gamer|live streamer|magewell|cam ?link|razer ripsaw|ripsaw|evga|xr1|genki|ezcap|mirabox|" +
        @"hd60|4k60|4k ?pro|gc\d{3}|bu\d{3}|pro capture|usb ?3\.?0 ?video|ms2109|ms2130|uvc ?capture|video grabber|grabber|blackmagic|decklink|intensity|ultrastudio|" +
        @"aja|epiphan|yuan|sc\d{3}n|startech|j5create|digitnow|rocketek|guermok|acasis|ugreen.*(?:capture|hdmi)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Virtual = new(@"virtual|obs|ndi|snap ?camera|xsplit|droidcam|iriun|epoccam|camo\b|nvidia broadcast|manycam|vcam",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Cam = new(@"webcam|web cam|camera|câmera|\bcam\b|facetime|integrated|c9[0-9]{2}|c6[0-9]{2}|brio|kiyo|streamcam|lifecam|hd pro|ir camera",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static VideoDeviceKind Classify(string name) =>
        Virtual.IsMatch(name) ? VideoDeviceKind.Virtual
        : Card.IsMatch(name) ? VideoDeviceKind.CaptureCard
        : Cam.IsMatch(name) ? VideoDeviceKind.Webcam
        : name.Equals("USB Video", StringComparison.OrdinalIgnoreCase) ? VideoDeviceKind.CaptureCard   // placas HDMI baratas (chip MS2109) aparecem assim
        : VideoDeviceKind.Other;

    /// <summary>Os dispositivos com o tipo, placas de captura primeiro, depois "vídeo", webcams e câmeras virtuais.</summary>
    public static IReadOnlyList<VideoDevice> Sort(IEnumerable<string> names) =>
        names.Select(n => new VideoDevice(n, Classify(n)))
             .OrderBy(d => d.Kind switch { VideoDeviceKind.CaptureCard => 0, VideoDeviceKind.Other => 1, VideoDeviceKind.Webcam => 2, _ => 3 })
             .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
             .ToList();

    /// <summary>A placa mais provável para abrir sozinha (null se não há nenhuma com cara de placa de captura).</summary>
    public static string? Guess(IEnumerable<string> names) => Sort(names).FirstOrDefault(d => d.Kind == VideoDeviceKind.CaptureCard)?.Name;

    /// <summary>
    /// Placas que o Windows enxerga pelo driver (Gerenciador de Dispositivos: câmeras, imagem e mídia), mesmo as que ainda não entregam
    /// vídeo para os programas. Serve para avisar "a placa está ligada, mas falta o driver de vídeo".
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static IReadOnlyList<string> FromDrivers()
    {
        var list = new List<string>();
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT Name, PNPClass FROM Win32_PnPEntity WHERE PNPClass = 'Camera' OR PNPClass = 'Image' OR PNPClass = 'MEDIA'");
            foreach (var o in searcher.Get())
                if (o["Name"] is string n && n.Length > 0 && Classify(n) == VideoDeviceKind.CaptureCard && !list.Contains(n)) list.Add(n);
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or PlatformNotSupportedException) { }
        return list;
    }

    /// <summary>Placas que o driver mostra mas que não aparecem como vídeo para os programas (comparando as palavras do nome).</summary>
    public static IReadOnlyList<string> MissingVideo(IEnumerable<string> fromDrivers, IEnumerable<string> videoNames)
    {
        var video = videoNames.Select(CaptureCardAudio.Tokens).ToList();
        return fromDrivers.Where(d =>
        {
            var t = CaptureCardAudio.Tokens(d);
            return t.Count > 0 && !video.Any(v => v.Any(t.Contains));
        }).ToList();
    }
}
