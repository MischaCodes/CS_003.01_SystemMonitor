using System.Net;
using System.Net.Http;

namespace SystemMonitor.Infrastructure;

/// <summary>
/// Fragt die öffentliche IP-Adresse dieses Anschlusses ab, wie das Internet sie sieht. Das geschieht nur auf Knopfdruck:
/// Dabei geht eine Anfrage an einen Fremddienst (api.ipify.org). Gesendet wird nichts außer der Anfrage selbst.
/// </summary>
public sealed class PublicIpClient
{
    /// <summary>Adresse des Dienstes; liefert die IP-Adresse des Anfragenden als reinen Text.</summary>
    public const string Service = "https://api.ipify.org";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SystemMonitor");   // allgemeiner Programmname, keine persönlichen Angaben
        return client;
    }

    /// <summary>Liest die öffentliche Adresse; null bei Fehler (kein Internet, Dienst nicht erreichbar, unsinnige Antwort).</summary>
    public async Task<string?> ReadAsync()
    {
        try
        {
            var text = (await Http.GetStringAsync(Service)).Trim();
            return IPAddress.TryParse(text, out var address) ? address.ToString() : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return null;
        }
    }
}
