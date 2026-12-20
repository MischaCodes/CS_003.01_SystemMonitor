using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using SystemMonitor.Domain;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Misst den Netzwerkzustand auf den unteren OSI-Schichten:
/// Adapter und Zähler (Schicht 1–2), Ping zu Gateway und Internet (Schicht 3), DNS-Auflösung (Schicht 7).
/// </summary>
public sealed partial class NetworkProbe
{
    /// <summary>
    /// Erkennt die von Windows angelegten Filterschichten eines Adapters (z. B. „WLAN-QoS Packet Scheduler-0000“,
    /// „Ethernet-WFP Native MAC Layer LightWeight Filter-0000“). Sie sind keine echten Adapter und werden nicht angezeigt.
    /// </summary>
    [GeneratedRegex(@"-\d{4}$")]
    private static partial Regex FilterLayerName();

    /// <summary>Namensauflösung, die beim DNS-Test abgefragt wird.</summary>
    private const string DnsTestHost = "www.microsoft.com";

    /// <summary>Zeitlimit für einen Ping in Millisekunden.</summary>
    private const int PingTimeoutMs = 1500;

    /// <summary>Internet-Ziel für den Ping (öffentlicher DNS-Server von Cloudflare, per IP, ohne Namensauflösung).</summary>
    public const string InternetTarget = "1.1.1.1";

    /// <summary>Liefert eine Momentaufnahme aller Netzwerkadapter außer Loopback.</summary>
    public List<AdapterSnapshot> GetAdapters()
    {
        var list = new List<AdapterSnapshot>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback || FilterLayerName().IsMatch(nic.Name))
            {
                continue;
            }

            var props = nic.GetIPProperties();
            var ipv4 = props.UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "";
            var gateway = props.GatewayAddresses
                .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "";
            var up = nic.OperationalStatus == OperationalStatus.Up;
            // DNS-Server des Adapters; die alten „site-local“-Platzhalter (fec0:0:0:ffff::…) legt Windows für IPv6 an und sind keine echten Server.
            var dns = string.Join(", ", props.DnsAddresses
                .Where(a => !a.ToString().StartsWith("fec0:", StringComparison.OrdinalIgnoreCase))
                .Select(a => a.ToString()));

            // Die Zähler sind bei getrennten Adaptern oft nicht lesbar; dann gilt 0.
            long received = 0, sent = 0;
            try
            {
                var stats = nic.GetIPv4Statistics();
                received = stats.BytesReceived;
                sent = stats.BytesSent;
            }
            catch (NetworkInformationException)
            {
                // Adapter verschwunden oder ohne IPv4: Zähler bleiben 0.
            }

            list.Add(new AdapterSnapshot(nic.Id, nic.Name, KindText(nic.NetworkInterfaceType), up,
                nic.Speed, received, sent, ipv4, gateway, dns));
        }
        return list;
    }

    /// <summary>Pingt ein Ziel an. Fehlgeschlagene Versuche (Zeitüberschreitung, Netz weg) liefern Success = false.</summary>
    public async Task<PingResult> PingAsync(string target)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(target, PingTimeoutMs);
            return new PingResult(target, reply.Status == IPStatus.Success, reply.Status == IPStatus.Success ? reply.RoundtripTime : 0);
        }
        catch (Exception ex) when (ex is PingException or SocketException or InvalidOperationException)
        {
            return new PingResult(target, false, 0);
        }
    }

    /// <summary>Prüft, ob die Namensauflösung funktioniert (OSI-Schicht 7).</summary>
    public async Task<bool> DnsWorksAsync()
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(DnsTestHost);
            return addresses.Length > 0;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>Deutsche Kurzbezeichnung der Adapterart.</summary>
    private static string KindText(NetworkInterfaceType type) => type switch
    {
        NetworkInterfaceType.Wireless80211 => "WLAN",
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => "LAN",
        NetworkInterfaceType.Tunnel => "Tunnel/VPN",
        NetworkInterfaceType.Ppp => "VPN/PPP",
        (NetworkInterfaceType)53 => "Virtuell/VPN",   // „Proprietary virtual“: z. B. NordLynx, VMware.
        _ => $"Typ {(int)type}"
    };
}
