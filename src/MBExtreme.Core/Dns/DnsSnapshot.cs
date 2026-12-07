using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace MBExtreme.Core.Dns;

/// <summary>DNS de uma placa antes da troca: automático (do roteador, por DHCP) ou a lista fixa que estava configurada.</summary>
public sealed record AdapterDns(string AdapterId, string Name, bool Automatic, IReadOnlyList<string> Servers);

/// <summary>
/// Foto do DNS de todas as placas ativas tirada antes de trocar, guardada num arquivo. A Central Desfazer usa a foto para voltar
/// cada placa exatamente como estava (fixo ou automático).
/// </summary>
public sealed record DnsSnapshot(DateTimeOffset TakenAt, IReadOnlyList<AdapterDns> Adapters)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Pasta das fotos, ao lado do diário.</summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "dns-antes");

    /// <summary>Lê o valor "NameServer" do registro da placa: vazio quer dizer automático; senão, IPs separados por vírgula ou espaço.</summary>
    public static IReadOnlyList<string> ParseNameServer(string? value) =>
        (value ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(IsIp).Distinct().ToList();

    public static bool IsIp(string text) =>
        IPAddress.TryParse(text, out var a) && (a.AddressFamily == AddressFamily.InterNetwork || a.AddressFamily == AddressFamily.InterNetworkV6);

    /// <summary>Comando do PowerShell que volta uma placa como estava. Só aceita IPs válidos (nada de texto livre no comando).</summary>
    public static string RestoreCommand(AdapterDns adapter, int interfaceIndex)
    {
        if (interfaceIndex <= 0) throw new ArgumentOutOfRangeException(nameof(interfaceIndex));
        if (adapter.Automatic || adapter.Servers.Count == 0)
            return $"Set-DnsClientServerAddress -InterfaceIndex {interfaceIndex} -ResetServerAddresses; Clear-DnsClientCache";
        if (adapter.Servers.Any(s => !IsIp(s))) throw new ArgumentException("Endereço DNS inválido na foto.", nameof(adapter));
        string list = string.Join(",", adapter.Servers.Select(s => $"'{IPAddress.Parse(s)}'"));
        return $"Set-DnsClientServerAddress -InterfaceIndex {interfaceIndex} -ServerAddresses ({list}); Clear-DnsClientCache";
    }

    /// <summary>Texto curto para a Central Desfazer: "Ethernet: automático · Wi-Fi: 1.1.1.1, 8.8.8.8".</summary>
    public string Describe() => string.Join(" · ", Adapters.Select(a => $"{a.Name}: {(a.Automatic ? "automático" : string.Join(", ", a.Servers))}"));

    public string Save(string? folder = null)
    {
        folder ??= DefaultFolder;
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, $"dns-{TakenAt:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}.json");
        File.WriteAllText(file, JsonSerializer.Serialize(this, Json));
        return file;
    }

    /// <summary>Lê uma foto salva; null se o arquivo sumiu ou está estragado.</summary>
    public static DnsSnapshot? Load(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var snap = JsonSerializer.Deserialize<DnsSnapshot>(File.ReadAllText(file), Json);
            return snap is { Adapters.Count: > 0 } ? snap : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
