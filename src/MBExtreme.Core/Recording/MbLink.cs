using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MBExtreme.Core.Recording;

// MB Link: live com 2 PCs pela rede da casa. O PC1 (jogo) captura, codifica no chip de vídeo da placa e manda a imagem e o som em
// MPEG-TS por UDP só para o PC2 que digitou o código certo. O PC2 recebe como fonte da cena e faz as cenas, a live e a gravação.
// Portas: 47260 (UDP, aviso "estou aqui"), 47261 (TCP, pareamento pelo código), 47263 (UDP, vídeo e som chegando no PC2).

/// <summary>O aviso que o PC1 manda pela rede a cada segundo: nome, imagem e se está pronto.</summary>
public sealed record MbLinkBeacon(string Name, int Width, int Height, int Fps, string Codec, int Version = MbLink.Version);

/// <summary>Um PC1 achado na rede.</summary>
public sealed record MbLinkHostInfo(string Name, IPAddress Address, int Width, int Height, int Fps, string Codec, DateTime SeenUtc)
{
    public string Title => $"{Name} · {Address} · {Width}×{Height} · {Fps} fps · {Codec.ToUpperInvariant()}";
}

public static class MbLink
{
    public const int Version = 1;
    public const int BeaconPort = 47260;
    public const int PairPort = 47261;
    public const int MediaPort = 47263;
    public const int MaxNameLength = 40;

    /// <summary>Qualidades na rede: Leve, Equilibrada e Máxima (Mbps). Rede de 1 Gbps aguenta as três com folga.</summary>
    public static readonly int[] Qualities = { 20, 40, 80 };

    private const string Magic = "mbx-link";

    // ---------------------------------------------------------------- aviso (beacon)

    public static byte[] Encode(MbLinkBeacon b) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        m = Magic, v = b.Version, n = Clean(b.Name), w = b.Width, h = b.Height, f = b.Fps, c = b.Codec,
    });

    /// <summary>Lê um aviso; null se não for do MB Link ou vier com dados estranhos (nada de rede é confiável).</summary>
    public static MbLinkBeacon? Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length is 0 or > 1024) return null;
        try
        {
            using var doc = JsonDocument.Parse(data.ToArray());
            var r = doc.RootElement;
            if (!r.TryGetProperty("m", out var m) || m.GetString() != Magic) return null;
            int v = r.GetProperty("v").GetInt32();
            string name = Clean(r.GetProperty("n").GetString());
            int w = r.GetProperty("w").GetInt32(), h = r.GetProperty("h").GetInt32(), f = r.GetProperty("f").GetInt32();
            string c = r.GetProperty("c").GetString() ?? "";
            if (v != Version || name.Length == 0 || w is < 160 or > 7680 || h is < 120 or > 4320 || f is < 10 or > 240 || c is not ("h264" or "hevc" or "av1")) return null;
            return new MbLinkBeacon(name, w, h, f, c, v);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>Nome do PC sem caracteres de controle nem coisas que confundem a tela.</summary>
    public static string Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var sb = new StringBuilder();
        foreach (char ch in name.Trim())
            if (char.IsLetterOrDigit(ch) || ch is ' ' or '-' or '_' or '.') sb.Append(ch);
        string s = sb.ToString().Trim();
        return s.Length > MaxNameLength ? s[..MaxNameLength] : s;
    }

    // ---------------------------------------------------------------- código de pareamento

    /// <summary>Código de 6 números, sorteado com o gerador seguro do sistema.</summary>
    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static string NormalizeCode(string? code) => new((code ?? "").Where(char.IsDigit).ToArray());

    /// <summary>Compara o código sem vazar pelo tempo quantos números estavam certos.</summary>
    public static bool CodeMatches(string expected, string? given)
    {
        var a = Encoding.ASCII.GetBytes(NormalizeCode(expected));
        var b = Encoding.ASCII.GetBytes(NormalizeCode(given));
        return a.Length == 6 && b.Length == 6 && CryptographicOperations.FixedTimeEquals(a, b);
    }

    public static string ShowCode(string code) => code.Length == 6 ? code[..3] + " " + code[3..] : code;

    // ---------------------------------------------------------------- endereços do FFmpeg

    /// <summary>Saída do PC1: vídeo e som em MPEG-TS por UDP, só para o PC2 pareado (pacotes de 1316 bytes, o padrão do MPEG-TS).</summary>
    public static string OutputUrl(IPAddress receiver, int port = MediaPort) => $"udp://{receiver}:{port}?pkt_size=1316";

    /// <summary>Entrada do PC2: escuta a porta e só aceita pacotes do PC1 pareado; buffer grande e sem parar se encher.</summary>
    public static string InputUrl(IPAddress sender, int port = MediaPort) =>
        $"udp://0.0.0.0:{port}?sources={sender}&fifo_size=1000000&overrun_nonfatal=1&buffer_size=8388608";

    /// <summary>Saída aceita: udp:// para um IP da rede local, sem nada que quebre a linha do FFmpeg.</summary>
    public static bool IsLinkOutput(string? url)
    {
        if (url is null || !url.StartsWith("udp://", StringComparison.Ordinal) || url.IndexOfAny(new[] { ' ', '"', '\'', '|', ';', '[', ']', '\r', '\n' }) >= 0) return false;
        string host = url[6..].Split(':')[0];
        return IPAddress.TryParse(host, out var ip) && IsLocal(ip);
    }

    /// <summary>Endereço que o programa aceita como entrada de rede (montado por ele mesmo; nada vindo de fora vira comando).</summary>
    public static bool IsLinkInput(string? url) =>
        url is not null && url.StartsWith("udp://0.0.0.0:", StringComparison.Ordinal) && url.Contains("?sources=", StringComparison.Ordinal)
        && url.IndexOfAny(new[] { ' ', '"', '\'', '|', ';', '[', ']', '\r', '\n' }) < 0;

    /// <summary>Argumentos de entrada no PC2: pouca espera, decodificação pela placa de vídeo quando der.</summary>
    public static string[] InputArgs(string url) => new[]
    {
        "-hwaccel", "auto", "-fflags", "nobuffer", "-flags", "low_delay", "-thread_queue_size", "1024", "-f", "mpegts", "-i", url,
    };

    // ---------------------------------------------------------------- pareamento (mensagens)

    public sealed record PairRequest(string Code, string Name);

    public sealed record PairReply(bool Ok, string Message, int Width = 0, int Height = 0, int Fps = 0);

    public static byte[] EncodeRequest(PairRequest p) => JsonSerializer.SerializeToUtf8Bytes(new { m = Magic, code = NormalizeCode(p.Code), n = Clean(p.Name) });

    public static PairRequest? DecodeRequest(ReadOnlySpan<byte> data)
    {
        if (data.Length is 0 or > 512) return null;
        try
        {
            using var doc = JsonDocument.Parse(data.ToArray());
            var r = doc.RootElement;
            if (!r.TryGetProperty("m", out var m) || m.GetString() != Magic) return null;
            return new PairRequest(NormalizeCode(r.GetProperty("code").GetString()), Clean(r.GetProperty("n").GetString()));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    public static byte[] EncodeReply(PairReply p) => JsonSerializer.SerializeToUtf8Bytes(new { ok = p.Ok, msg = p.Message, w = p.Width, h = p.Height, f = p.Fps });

    public static PairReply? DecodeReply(ReadOnlySpan<byte> data)
    {
        if (data.Length is 0 or > 1024) return null;
        try
        {
            using var doc = JsonDocument.Parse(data.ToArray());
            var r = doc.RootElement;
            return new PairReply(r.GetProperty("ok").GetBoolean(), r.GetProperty("msg").GetString() ?? "", r.GetProperty("w").GetInt32(), r.GetProperty("h").GetInt32(), r.GetProperty("f").GetInt32());
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    /// <summary>Endereço da rede local? (o MB Link só conversa com PCs da casa: 10.x, 172.16–31.x, 192.168.x e 169.254.x)</summary>
    public static bool IsLocal(IPAddress a)
    {
        if (IPAddress.IsLoopback(a)) return true;
        if (a.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }
}

/// <summary>
/// Trava de tentativas: depois de 5 códigos errados do mesmo PC, recusa por 1 minuto (ninguém adivinha o código no chute).
/// </summary>
public sealed class PairGuard
{
    public const int MaxTries = 5;
    public static readonly TimeSpan Lock = TimeSpan.FromMinutes(1);
    private readonly Dictionary<IPAddress, (int Fails, DateTime Until)> _state = new();

    public bool Locked(IPAddress who, DateTime now) => _state.TryGetValue(who, out var s) && s.Until > now;

    public void Fail(IPAddress who, DateTime now)
    {
        var s = _state.TryGetValue(who, out var cur) ? cur : (0, DateTime.MinValue);
        int fails = s.Item1 + 1;
        _state[who] = fails >= MaxTries ? (0, now + Lock) : (fails, DateTime.MinValue);
    }

    public void Ok(IPAddress who) => _state.Remove(who);
}

/// <summary>PC1: avisa na rede que está pronto e espera o PC2 digitar o código. Quando o código bate, avisa quem é o PC2.</summary>
public sealed class MbLinkHost : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly PairGuard _guard = new();
    private TcpListener? _listener;

    public MbLinkHost(string name, string code, Func<MbLinkBeacon> describe)
    {
        Name = MbLink.Clean(name);
        Code = code;
        Describe = describe;
    }

    public string Name { get; }
    public string Code { get; }
    public Func<MbLinkBeacon> Describe { get; }

    /// <summary>Um PC2 acertou o código: o endereço dele e o nome.</summary>
    public event Action<IPAddress, string>? Paired;

    /// <summary>Alguém errou o código (para mostrar na tela).</summary>
    public event Action<IPAddress>? Refused;

    public void Start(int pairPort = MbLink.PairPort, bool beacon = true)
    {
        _listener = new TcpListener(IPAddress.Any, pairPort);
        _listener.Start();
        _ = Task.Run(() => AcceptLoop(_listener, _cts.Token));
        if (beacon) _ = Task.Run(() => BeaconLoop(_cts.Token));
    }

    public int Port => (_listener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;

    private async Task BeaconLoop(CancellationToken ct)
    {
        using var udp = new UdpClient { EnableBroadcast = true };
        var target = new IPEndPoint(IPAddress.Broadcast, MbLink.BeaconPort);
        while (!ct.IsCancellationRequested)
        {
            try { var data = MbLink.Encode(Describe()); await udp.SendAsync(data, data.Length, target); }
            catch (SocketException) { }
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { break; }
        }
    }

    private async Task AcceptLoop(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { break; }
            _ = Task.Run(() => HandleAsync(client, ct));
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            if (client.Client.RemoteEndPoint is not IPEndPoint remote || !MbLink.IsLocal(remote.Address)) return;
            var who = remote.Address.IsIPv4MappedToIPv6 ? remote.Address.MapToIPv4() : remote.Address;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var stream = client.GetStream();
                var buffer = new byte[512];
                int n = await stream.ReadAsync(buffer, timeout.Token);
                var request = MbLink.DecodeRequest(buffer.AsSpan(0, n));
                MbLink.PairReply reply;
                if (_guard.Locked(who, DateTime.UtcNow)) reply = new(false, "Muitas tentativas erradas. Espere 1 minuto.");
                else if (request is null || !MbLink.CodeMatches(Code, request.Code))
                {
                    _guard.Fail(who, DateTime.UtcNow);
                    Refused?.Invoke(who);
                    reply = new(false, "Código errado. Confira o código que aparece no PC do jogo.");
                }
                else
                {
                    _guard.Ok(who);
                    var b = Describe();
                    reply = new(true, "Conectado.", b.Width, b.Height, b.Fps);
                    Paired?.Invoke(who, request.Name);
                }
                var data = MbLink.EncodeReply(reply);
                await stream.WriteAsync(data, timeout.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException) { }
        }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        try { _listener?.Stop(); } catch (SocketException) { }
    }
}

/// <summary>PC2: escuta os avisos dos PCs1 na rede e faz o pareamento pelo código.</summary>
public sealed class MbLinkFinder : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<IPAddress, MbLinkHostInfo> _hosts = new();
    private readonly object _gate = new();

    /// <summary>Lista mudou (um PC1 apareceu ou sumiu).</summary>
    public event Action? Changed;

    public void Start(int port = MbLink.BeaconPort) => _ = Task.Run(() => ListenLoop(port, _cts.Token));

    /// <summary>PCs vistos nos últimos 5 segundos.</summary>
    public IReadOnlyList<MbLinkHostInfo> Hosts
    {
        get
        {
            lock (_gate)
            {
                var now = DateTime.UtcNow;
                return _hosts.Values.Where(h => now - h.SeenUtc < TimeSpan.FromSeconds(5)).OrderBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }
    }

    private async Task ListenLoop(int port, CancellationToken ct)
    {
        UdpClient udp;
        try
        {
            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
        }
        catch (SocketException) { return; }
        using (udp)
        {
            while (!ct.IsCancellationRequested)
            {
                UdpReceiveResult got;
                try { got = await udp.ReceiveAsync(ct); }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { break; }
                if (!MbLink.IsLocal(got.RemoteEndPoint.Address) || MbLink.Decode(got.Buffer) is not { } b) continue;
                bool isNew;
                lock (_gate)
                {
                    isNew = !_hosts.ContainsKey(got.RemoteEndPoint.Address);
                    _hosts[got.RemoteEndPoint.Address] = new MbLinkHostInfo(b.Name, got.RemoteEndPoint.Address, b.Width, b.Height, b.Fps, b.Codec, DateTime.UtcNow);
                }
                if (isNew) Changed?.Invoke();
            }
        }
    }

    /// <summary>Manda o código para o PC1. Sem resposta em 5 s, desiste.</summary>
    public static async Task<MbLink.PairReply> PairAsync(IPAddress host, string code, string myName, int port = MbLink.PairPort, CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
            var stream = client.GetStream();
            await stream.WriteAsync(MbLink.EncodeRequest(new MbLink.PairRequest(code, myName)), timeout.Token);
            var buffer = new byte[1024];
            int n = await stream.ReadAsync(buffer, timeout.Token);
            return MbLink.DecodeReply(buffer.AsSpan(0, n)) ?? new MbLink.PairReply(false, "Resposta estranha do outro PC.");
        }
        catch (OperationCanceledException) { return new(false, "O PC do jogo não respondeu. Confira se o MB Link está ligado nele e se o Firewall do Windows deixou."); }
        catch (SocketException ex) { return new(false, "Não deu para falar com o PC do jogo: " + ex.Message); }
        catch (IOException ex) { return new(false, "A conexão caiu: " + ex.Message); }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
    }
}
