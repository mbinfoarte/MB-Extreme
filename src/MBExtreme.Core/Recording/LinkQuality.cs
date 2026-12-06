using System.Net.NetworkInformation;

namespace MBExtreme.Core.Recording;

/// <summary>Como este PC está ligado à rede da casa (lido do Windows, sem mandar nada pela rede).</summary>
public sealed record LinkConnection(bool Wired, bool Wireless, long SpeedBitsPerSecond, string Name);

/// <summary>
/// Qualidade do MB Link sugerida pela conexão: cabo de 1 Gbps aguenta a Máxima; cabo de 100 Mbps ou Wi-Fi rápido, a Equilibrada;
/// Wi-Fi comum, a Leve. É uma estimativa pela velocidade da placa de rede, não uma medição.
/// </summary>
public static class LinkQuality
{
    /// <summary>Índice em <see cref="MbLink.Qualities"/> (0 Leve, 1 Equilibrada, 2 Máxima).</summary>
    public static int Suggest(LinkConnection? link)
    {
        if (link is null || link.SpeedBitsPerSecond <= 0) return 1;
        long mbps = link.SpeedBitsPerSecond / 1_000_000;
        if (link.Wired) return mbps >= 1000 ? 2 : mbps >= 100 ? 1 : 0;
        return mbps >= 600 ? 1 : 0;   // Wi-Fi: a velocidade anunciada é bem maior que a real
    }

    public static string Describe(LinkConnection? link)
    {
        if (link is null) return "Não consegui ver a conexão deste PC.";
        string speed = link.SpeedBitsPerSecond >= 1_000_000_000
            ? $"{link.SpeedBitsPerSecond / 1_000_000_000.0:0.#} Gbps"
            : $"{link.SpeedBitsPerSecond / 1_000_000} Mbps";
        return (link.Wired ? "Cabo de rede" : link.Wireless ? "Wi-Fi" : "Rede") + " de " + speed;
    }

    /// <summary>Aviso curto do Wi-Fi: o cabo é sempre melhor para 2 PCs.</summary>
    public static string? Advice(LinkConnection? link) =>
        link is { Wired: false } ? "Pelo Wi-Fi pode travar. Se der, ligue os dois PCs no roteador por cabo." : null;

    /// <summary>A placa de rede ativa com saída para a internet (a que o MB Link usa na prática).</summary>
    public static LinkConnection? Current()
    {
        try
        {
            var nic = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Where(n => n.GetIPProperties().GatewayAddresses.Count > 0)
                .OrderByDescending(n => n.Speed)
                .FirstOrDefault();
            if (nic is null) return null;
            bool wireless = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            bool wired = !wireless && nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Ethernet3Megabit;
            return new LinkConnection(wired, wireless, Math.Max(0, nic.Speed), nic.Name);
        }
        catch (NetworkInformationException) { return null; }
    }

    /// <summary>Linha da janelinha de envio: "Enviando para PC-LIVE · 40 Mbps · tudo certo".</summary>
    public static string SendingLine(string receiver, double bitrateKbps, double speed, bool running)
    {
        if (!running) return $"Conectado a {receiver} · começando...";
        string mbps = bitrateKbps > 0 ? $"{bitrateKbps / 1000:0} Mbps" : "— Mbps";
        string state = speed is > 0 and < 0.9 ? "o PC está atrasando" : "tudo certo";
        return $"Enviando para {receiver} · {mbps} · {state}";
    }
}
