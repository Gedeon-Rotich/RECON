using Xunit;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

public sealed class CheckpointEnvelopeValidatorTests
{
    private const string Secret = "recon-test-secret-that-is-at-least-32-bytes-long";
    private const string Match = "match_123";
    private const string Environment = "production";

    [Fact]
    public void AcceptsValidSignedEnvelope()
    {
        var envelope = CreateEnvelope(Match, Environment, 7, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Assert.True(RECONCheckpointEnvelopeValidator.Verify(envelope, Match, Environment, 7, Secret));
    }

    [Fact]
    public void RejectsModifiedPayload()
    {
        var envelope = CreateEnvelope(Match, Environment, 7, DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            .Replace(Match, "match_999", StringComparison.Ordinal);
        Assert.False(RECONCheckpointEnvelopeValidator.Verify(envelope, Match, Environment, 7, Secret));
    }

    [Fact]
    public void RejectsWrongIdentityAndSequence()
    {
        var envelope = CreateEnvelope(Match, Environment, 7, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Assert.False(RECONCheckpointEnvelopeValidator.Verify(envelope, "another_match", Environment, 7, Secret));
        Assert.False(RECONCheckpointEnvelopeValidator.Verify(envelope, Match, "staging", 7, Secret));
        Assert.False(RECONCheckpointEnvelopeValidator.Verify(envelope, Match, Environment, 8, Secret));
    }

    [Theory]
    [InlineData(-46)]
    [InlineData(6)]
    public void RejectsStaleOrFutureDatedEnvelope(long offset)
    {
        var envelope = CreateEnvelope(Match, Environment, 7, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + offset);
        Assert.False(RECONCheckpointEnvelopeValidator.Verify(envelope, Match, Environment, 7, Secret));
    }

    [Fact]
    public void RejectsShortSecretAndMalformedJson()
    {
        var envelope = CreateEnvelope(Match, Environment, 7, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Assert.False(RECONCheckpointEnvelopeValidator.Verify(envelope, Match, Environment, 7, "short"));
        Assert.False(RECONCheckpointEnvelopeValidator.Verify("{not-json", Match, Environment, 7, Secret));
    }

    private static string CreateEnvelope(string match, string environment, int sequence, long savedAt)
    {
        string payload = JsonSerializer.Serialize(new {
            SchemaVersion = 1, MatchId = match, EnvironmentId = environment,
            Sequence = sequence, SavedAtUnixSeconds = savedAt
        });
        byte[] key;
        using (var derivation = new HMACSHA256(Encoding.UTF8.GetBytes(Secret)))
            key = derivation.ComputeHash(Encoding.UTF8.GetBytes("RECON_MATCH_CHECKPOINT_V1"));
        using var hmac = new HMACSHA256(key);
        string signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        return JsonSerializer.Serialize(new { Payload = payload, Signature = signature });
    }
}