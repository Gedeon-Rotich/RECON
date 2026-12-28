using System;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Obtains an optional public IPv4 placement hint from RECON's own HTTPS endpoint.
/// The returned value is client-controlled and spoofable. It must never be used
/// for identity, authorization, anti-cheat, or admission decisions.
/// </summary>
public sealed class RECONPlacementHintProvider : MonoBehaviour
{
    [SerializeField] private string placementIpEndpoint = "";

    /// <summary>
    /// Call only after the player has been shown the public-IP placement disclosure
    /// and has actively opted in. The endpoint must be an HTTPS endpoint operated
    /// by RECON and return a plain-text IPv4 address.
    /// </summary>
    public async Task<string> GetPlacementIPv4Async(bool playerConsented)
    {
        if (!playerConsented)
            throw new InvalidOperationException("Player has not consented to public-IP-based server placement.");

        if (!Uri.TryCreate(placementIpEndpoint, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("Configure RECON's own HTTPS placement-IP endpoint.");

        using (var request = UnityWebRequest.Get(uri))
        {
            request.timeout = 5;
            request.downloadHandler = new DownloadHandlerBuffer();
            await request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
                throw new InvalidOperationException("Could not obtain a placement hint from RECON's endpoint.");

            var value = request.downloadHandler.text.Trim();
            if (!TryParsePublicIPv4(value, out var normalized))
                throw new InvalidOperationException("RECON's placement endpoint did not return a valid public IPv4 address.");

            return normalized;
        }
    }

    /// <summary>
    /// Strict dotted-decimal IPv4 validation. Rejects private, loopback,
    /// link-local, carrier-grade NAT, documentation, multicast and reserved ranges.
    /// This is input hygiene only, not proof that the address belongs to this player.
    /// </summary>
    public static bool TryParsePublicIPv4(string value, out string normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 15)
            return false;

        var parts = value.Split('.');
        if (parts.Length != 4)
            return false;

        var octets = new int[4];
        for (var i = 0; i < 4; i++)
        {
            if (parts[i].Length == 0 || parts[i].Length > 3 ||
                (parts[i].Length > 1 && parts[i][0] == '0') ||
                !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out octets[i]) ||
                octets[i] < 0 || octets[i] > 255)
                return false;
        }

        var a = octets[0];
        var b = octets[1];
        var c = octets[2];
        var d = octets[3];

        var blocked =
            a == 0 || a == 10 || a == 127 || a >= 224 ||
            (a == 100 && b >= 64 && b <= 127) ||
            (a == 169 && b == 254) ||
            (a == 172 && b >= 16 && b <= 31) ||
            (a == 192 && (b == 0 || b == 168 || (b == 88 && c == 99))) ||
            (a == 198 && (b == 18 || b == 19 || (b == 51 && c == 100))) ||
            (a == 203 && b == 0 && c == 113) ||
            (a == 255 && b == 255 && c == 255 && d == 255);

        if (blocked)
            return false;

        normalized = string.Join(".", octets);
        return true;
    }
}
