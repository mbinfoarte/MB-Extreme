using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using MBExtreme.Core.Operations;
using Microsoft.Win32;

namespace MBExtreme.Core.Dns;

/// <summary>
/// Aplica e restaura o DNS dos adaptadores de rede ativos. Requer administrador.
/// "Restaurar" volta o DNS para automático (DHCP).
/// </summary>
[SupportedOSPlatform("windows")]
public static class DnsApplier
{
    public static IReadOnlyList<NetworkInterface> ActiveAdapters() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                        && n.Supports(NetworkInterfaceComponent.IPv4)
                        && n.GetIPProperties().GatewayAddresses.Any(g =>
                            g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .ToList();

    public static string DescribeCurrent()
    {
        var parts = ActiveAdapters().Select(a =>
            $"{a.Name}: {string.Join(", ", a.GetIPProperties().DnsAddresses.Select(d => d.ToString()))}");
        var text = string.Join("  |  ", parts);
        return text.Length > 0 ? text : "Nenhum adaptador de rede ativo encontrado.";
    }

    public static Task ApplyAsync(DnsProvider provider, CancellationToken ct = default)
    {
        if (!IPAddress.TryParse(provider.Primary, out _) || !IPAddress.TryParse(provider.Secondary, out _))
            throw new ArgumentException("Endereço DNS inválido.", nameof(provider));

        return ForEachAdapterAsync(
            index => $"Set-DnsClientServerAddress -InterfaceIndex {index} -ServerAddresses ('{provider.Primary}','{provider.Secondary}'); Clear-DnsClientCache",
            ct);
    }

    public static Task RestoreAsync(CancellationToken ct = default) =>
        ForEachAdapterAsync(
            index => $"Set-DnsClientServerAddress -InterfaceIndex {index} -ResetServerAddresses; Clear-DnsClientCache",
            ct);

    /// <summary>Foto do DNS de cada placa ativa agora (fixo ou automático), lida do registro da placa.</summary>
    public static DnsSnapshot Capture()
    {
        var list = new List<AdapterDns>();
        foreach (var a in ActiveAdapters())
        {
            string? value = null;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{a.Id}");
                value = key?.GetValue("NameServer") as string;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            var servers = DnsSnapshot.ParseNameServer(value);
            list.Add(new AdapterDns(a.Id, a.Name, servers.Count == 0, servers));
        }
        return new DnsSnapshot(DateTimeOffset.Now, list);
    }

    /// <summary>
    /// Troca o DNS (ou volta para o automático, com <paramref name="provider"/> nulo) guardando antes a foto de como estava e
    /// registrando no diário, para a Central Desfazer conseguir voltar.
    /// </summary>
    public static async Task ChangeWithUndoAsync(DnsProvider? provider, CancellationToken ct = default)
    {
        var before = Capture();
        string file = before.Save();
        string title = provider is null ? "DNS voltou para o automático" : $"DNS trocado para {provider.Name}";
        var info = new OperationInfo("dns.change", OperationKind.Dns, title, NeedsAdmin: true, Reversible: true, TargetId: file);
        try
        {
            if (provider is null) await RestoreAsync(ct); else await ApplyAsync(provider, ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            OperationJournal.Shared.Record(info, OperationResult.Fail(ex.Message), DateTimeOffset.Now);
            throw;
        }
        OperationJournal.Shared.Record(info, OperationResult.Ok("Antes: " + before.Describe()), DateTimeOffset.Now);
    }

    /// <summary>Volta cada placa da foto exatamente como estava. Placa que não existe mais é pulada. Devolve quantas voltaram.</summary>
    public static async Task<int> RestoreSnapshotAsync(DnsSnapshot snapshot, CancellationToken ct = default)
    {
        var now = NetworkInterface.GetAllNetworkInterfaces().GroupBy(n => n.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        int done = 0;
        foreach (var a in snapshot.Adapters)
        {
            if (!now.TryGetValue(a.AdapterId, out var nic) || !nic.Supports(NetworkInterfaceComponent.IPv4)) continue;
            await RunPowerShellAsync(DnsSnapshot.RestoreCommand(a, nic.GetIPProperties().GetIPv4Properties().Index), ct);
            done++;
        }
        if (done == 0) throw new InvalidOperationException("As placas de rede da foto não existem mais neste PC.");
        return done;
    }

    private static async Task ForEachAdapterAsync(Func<int, string> command, CancellationToken ct)
    {
        var adapters = ActiveAdapters();
        if (adapters.Count == 0)
            throw new InvalidOperationException("Nenhum adaptador de rede ativo foi encontrado.");

        foreach (var adapter in adapters)
        {
            int index = adapter.GetIPProperties().GetIPv4Properties().Index;
            await RunPowerShellAsync(command(index), ct);
        }
    }

    private static async Task RunPowerShellAsync(string command, CancellationToken ct)
    {
        var info = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", command })
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("Não foi possível iniciar o PowerShell.");
        string error = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error)
                ? "O Windows recusou a alteração de DNS. Execute o programa como administrador."
                : error.Trim());
    }
}
