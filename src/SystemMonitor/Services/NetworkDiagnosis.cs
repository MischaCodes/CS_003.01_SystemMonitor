using SystemMonitor.Domain;

namespace SystemMonitor.Services;

/// <summary>Ergebnis der Netzwerkdiagnose: eine Zeile pro OSI-Schicht plus eine Gesamtbewertung.</summary>
/// <param name="Link">Zeile für Schicht 1–2 (Funk / Verbindung zum Router).</param>
/// <param name="Network">Zeile für Schicht 3 (IP-Erreichbarkeit).</param>
/// <param name="Application">Zeile für Schicht 7 (Namensauflösung).</param>
/// <param name="Verdict">Gesamtbewertung: auf welcher Schicht liegt das Problem?</param>
/// <param name="Healthy">Wahr, wenn alle gemessenen Schichten in Ordnung sind.</param>
public sealed record DiagnosisReport(string Link, string Network, string Application, string Verdict, bool Healthy);

/// <summary>
/// Wertet einen Netzwerkzustand von unten nach oben nach den OSI-Schichten aus:
/// Ein Fehler auf einer unteren Schicht erklärt alle Fehler darüber, daher wird immer
/// die unterste fehlerhafte Schicht als Ursache genannt. Reine Logik ohne Seiteneffekte.
/// </summary>
public static class NetworkDiagnosis
{
    /// <summary>Zusatz „ (Server: a, b)“ vom ersten aktiven Adapter mit Router; leer, wenn keine Server bekannt sind.</summary>
    private static string DnsServers(NetworkSnapshot snapshot)
    {
        var dns = snapshot.Adapters.Select(r => r.Adapter)
            .FirstOrDefault(a => a.IsUp && a.Gateway.Length > 0 && a.Dns.Length > 0)?.Dns ?? "";
        return dns.Length > 0 ? $" (Server: {dns})" : "";
    }

    /// <summary>Zusatz „, Zugangspunkt AA:BB:… (Hersteller)“; leer, wenn die Adresse nicht bekannt ist.</summary>
    private static string AccessPoint(WlanState wlan)
    {
        if (wlan.Bssid.Length == 0)
        {
            return "";
        }
        var maker = OuiTable.Default.Lookup(wlan.Bssid);
        return $", Zugangspunkt {wlan.Bssid}" + (maker.Length > 0 ? $" ({maker})" : "");
    }

    /// <summary>Bewertet einen Netzwerkzustand.</summary>
    public static DiagnosisReport Evaluate(NetworkSnapshot snapshot)
    {
        // Schicht 1–2: Gibt es einen WLAN-Adapter, und ist er verbunden?
        var wlan = snapshot.Wlan.FirstOrDefault(w => w.Connected) ?? snapshot.Wlan.FirstOrDefault();
        var linkOk = wlan is null || wlan.Connected;
        var link = wlan is null
            ? "Kein WLAN-Adapter (nur Kabel/andere)"
            : wlan.Connected
                ? $"WLAN verbunden mit „{wlan.Ssid}“, Signal {wlan.SignalPercent} %, {wlan.RxMbps}/{wlan.TxMbps} Mbit/s (Empfang/Senden)" + AccessPoint(wlan)
                : "WLAN NICHT verbunden";

        // Schicht 3: Router und Internet per Ping.
        var gatewayOk = snapshot.Gateway?.Success ?? true;     // Noch nicht gemessen gilt als „kein Fehler“.
        var internetOk = snapshot.Internet?.Success ?? true;
        var network = $"Router: {PingText(snapshot.Gateway)}  ·  Internet: {PingText(snapshot.Internet)}";

        // Schicht 7: DNS.
        var dnsOk = snapshot.DnsOk ?? true;
        var application = snapshot.DnsOk switch
        {
            null => "DNS: wird gemessen …",
            true => "DNS: Namensauflösung funktioniert" + DnsServers(snapshot),
            false => "DNS: Namensauflösung FEHLGESCHLAGEN"
        };

        // Gesamtbewertung: die unterste fehlerhafte Schicht ist die wahrscheinlichste Ursache.
        string verdict;
        if (!linkOk)
        {
            verdict = "Ursache auf Schicht 1–2: Die Funkverbindung zum Router besteht nicht.";
        }
        else if (!gatewayOk)
        {
            verdict = "Ursache auf Schicht 3: Funk steht, aber der Router antwortet nicht (Funkstörung, Router, Energiesparen des Adapters).";
        }
        else if (!internetOk)
        {
            verdict = "Ursache hinter dem Router: Der Router antwortet, aber das Internet ist nicht erreichbar (Anschluss des Providers).";
        }
        else if (!dnsOk)
        {
            verdict = "Ursache auf Schicht 7: Internet erreichbar, aber die Namensauflösung (DNS) fällt aus.";
        }
        else
        {
            verdict = "Alle gemessenen Schichten sind in Ordnung.";
        }

        return new DiagnosisReport(link, network, application, verdict, linkOk && gatewayOk && internetOk && dnsOk);
    }

    /// <summary>Kurztext eines Ping-Ergebnisses.</summary>
    private static string PingText(PingResult? ping) => ping switch
    {
        null => "–",
        { Success: true } => $"{ping.RoundTripMs} ms",
        _ => "keine Antwort"
    };
}
