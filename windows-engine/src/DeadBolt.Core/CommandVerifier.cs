using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using DeadBolt.Contracts;
using NSec.Cryptography;

namespace DeadBolt.Core;

/// <summary>
/// Verifies Ed25519-signed remote command envelopes with TTL and nonce replay protection.
/// </summary>
public sealed class CommandVerifier
{
    private readonly SignatureAlgorithm _ed25519 = SignatureAlgorithm.Ed25519;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _seenNonces = new();
    private readonly TimeSpan _maxClockSkew = TimeSpan.FromSeconds(30);

    public (bool Ok, string Reason) Verify(
        SignedCommandEnvelope envelope,
        string expectedTargetDeviceId,
        ReadOnlySpan<byte> signerRawPublicKey,
        DateTimeOffset nowUtc)
    {
        if (envelope.Version != 1)
            return (false, "Unsupported command envelope version.");

        if (!string.Equals(envelope.TargetDeviceId, expectedTargetDeviceId, StringComparison.OrdinalIgnoreCase))
            return (false, "Target device ID mismatch.");

        if (!DateTimeOffset.TryParse(envelope.IssuedAt, out var issuedAt) ||
            !DateTimeOffset.TryParse(envelope.ExpiresAt, out var expiresAt))
            return (false, "Invalid issuedAt or expiresAt timestamp.");

        if (issuedAt > nowUtc.Add(_maxClockSkew))
            return (false, "Command issued in the future.");

        if (expiresAt <= nowUtc)
            return (false, "Command has expired.");

        PruneExpiredNonces(nowUtc);
        var nonceKey = $"{envelope.SignerDeviceId}:{envelope.Nonce}";
        if (!_seenNonces.TryAdd(nonceKey, expiresAt))
            return (false, "Replay detected: nonce already used.");

        try
        {
            var pubKey = PublicKey.Import(_ed25519, signerRawPublicKey, KeyBlobFormat.RawPublicKey);
            var sig = Convert.FromBase64String(envelope.Ed25519Signature);
            var payload = Encoding.UTF8.GetBytes(BuildCanonicalPayload(envelope));
            if (!_ed25519.Verify(pubKey, payload, sig))
            {
                return (false, "Invalid Ed25519 signature.");
            }
            return (true, "ok");
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return (false, $"Malformed key or signature: {ex.Message}");
        }
    }

    public static string BuildCanonicalPayload(SignedCommandEnvelope e) =>
        string.Join('|',
            e.Version,
            e.CommandId,
            e.TargetDeviceId,
            e.SignerDeviceId,
            e.ModuleId,
            e.Action,
            e.Payload.GetRawText(),
            e.Nonce,
            e.IssuedAt,
            e.ExpiresAt,
            e.BiometricChallengeId ?? string.Empty);

    private void PruneExpiredNonces(DateTimeOffset nowUtc)
    {
        foreach (var kv in _seenNonces)
        {
            if (kv.Value <= nowUtc)
            {
                _seenNonces.TryRemove(kv.Key, out _);
            }
        }
    }
}
