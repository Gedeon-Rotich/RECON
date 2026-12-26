using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

public static class RECONCheckpointEnvelopeValidator
{
    public static bool Verify(string envelope, string matchId, string environmentId, int sequence, string secret)
    {
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32) return false;
        try
        {
            using var doc = JsonDocument.Parse(envelope);
            string payload = doc.RootElement.GetProperty("Payload").GetString() ?? "";
            string signature = doc.RootElement.GetProperty("Signature").GetString() ?? "";
            using var payloadDoc = JsonDocument.Parse(payload);
            var root = payloadDoc.RootElement;
            if (root.GetProperty("SchemaVersion").GetInt32() != 1 ||
                root.GetProperty("Sequence").GetInt32() != sequence ||
                root.GetProperty("MatchId").GetString() != matchId ||
                root.GetProperty("EnvironmentId").GetString() != environmentId) return false;
            long savedAt = root.GetProperty("SavedAtUnixSeconds").GetInt64();
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (savedAt > now + 5 || now - savedAt > 45) return false;
            byte[] masterKey = Encoding.UTF8.GetBytes(secret), checkpointKey;
            using (var derivation = new HMACSHA256(masterKey))
                checkpointKey = derivation.ComputeHash(Encoding.UTF8.GetBytes("RECON_MATCH_CHECKPOINT_V1"));
            using var hmac = new HMACSHA256(checkpointKey);
            byte[] expected = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
            byte[] supplied = Convert.FromBase64String(signature);
            return supplied.Length == expected.Length && CryptographicOperations.FixedTimeEquals(supplied, expected);
        }
        catch { return false; }
    }
}