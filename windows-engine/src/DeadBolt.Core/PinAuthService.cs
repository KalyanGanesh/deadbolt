using System.Security.Cryptography;
using System.Text;
using DeadBolt.Contracts;

namespace DeadBolt.Core;

/// <summary>
/// 4-digit App PIN verifier using PBKDF2-SHA256 with per-install salt and exponential backoff.
/// Never stores plaintext PINs; secrets are DPAPI-protected when persisted on disk.
/// </summary>
public sealed class PinAuthService
{
    private const int Iterations = 210_000;
    private readonly Lock _gate = new();
    private byte[] _salt;
    private byte[] _hash;
    private int _failedAttempts;
    private DateTimeOffset _lockedUntil = DateTimeOffset.MinValue;
    private readonly string? _storePath;

    public PinAuthService(string? storePath = null, string initialDevPin = "1234")
    {
        _storePath = storePath;
        if (storePath is not null && File.Exists(storePath))
        {
            var raw = ProtectedData.Unprotect(File.ReadAllBytes(storePath), null, DataProtectionScope.CurrentUser);
            _salt = raw[..16];
            _hash = raw[16..48];
        }
        else
        {
            _salt = RandomNumberGenerator.GetBytes(16);
            _hash = Derive(initialDevPin, _salt);
            Persist();
        }
    }

    public bool IsLockedOut(out int retryAfterSeconds)
    {
        lock (_gate)
        {
            var remaining = _lockedUntil - DateTimeOffset.UtcNow;
            if (remaining > TimeSpan.Zero)
            {
                retryAfterSeconds = (int)Math.Ceiling(remaining.TotalSeconds);
                return true;
            }
            retryAfterSeconds = 0;
            return false;
        }
    }

    public PinVerifyResult Verify(string pin)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (_lockedUntil > now)
            {
                var wait = (int)Math.Ceiling((_lockedUntil - now).TotalSeconds);
                return new PinVerifyResult(false, _failedAttempts, wait);
            }

            if (!IsValidPinFormat(pin))
            {
                return RecordFailure(now);
            }

            var candidate = Derive(pin, _salt);
            if (CryptographicOperations.FixedTimeEquals(candidate, _hash))
            {
                _failedAttempts = 0;
                _lockedUntil = DateTimeOffset.MinValue;
                return new PinVerifyResult(true, 0, 0);
            }

            return RecordFailure(now);
        }
    }

    public bool ChangePin(string currentPin, string newPin, out string error)
    {
        if (!IsValidPinFormat(newPin))
        {
            error = "New PIN must be exactly 4 ASCII digits.";
            return false;
        }

        var check = Verify(currentPin);
        if (!check.Valid)
        {
            error = check.RetryAfterSeconds > 0
                ? $"PIN locked. Retry in {check.RetryAfterSeconds}s."
                : "Current PIN is incorrect.";
            return false;
        }

        lock (_gate)
        {
            _salt = RandomNumberGenerator.GetBytes(16);
            _hash = Derive(newPin, _salt);
            Persist();
            error = string.Empty;
            return true;
        }
    }

    public static bool IsValidPinFormat(string? pin) =>
        pin is { Length: 4 } && pin.All(char.IsAsciiDigit);

    private PinVerifyResult RecordFailure(DateTimeOffset now)
    {
        _failedAttempts++;
        var delaySeconds = _failedAttempts < 3
            ? 0
            : Math.Min(300, (int)Math.Pow(2, _failedAttempts - 2) * 5);

        if (delaySeconds > 0)
        {
            _lockedUntil = now.AddSeconds(delaySeconds);
        }
        return new PinVerifyResult(false, _failedAttempts, delaySeconds);
    }

    private void Persist()
    {
        if (_storePath is null) return;
        var dir = Path.GetDirectoryName(_storePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var blob = new byte[_salt.Length + _hash.Length];
        Buffer.BlockCopy(_salt, 0, blob, 0, _salt.Length);
        Buffer.BlockCopy(_hash, 0, blob, _salt.Length, _hash.Length);
        var protectedBlob = ProtectedData.Protect(blob, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_storePath, protectedBlob);
    }

    private static byte[] Derive(string pin, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, Iterations, HashAlgorithmName.SHA256, 32);
}
