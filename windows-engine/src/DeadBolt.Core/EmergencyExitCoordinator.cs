using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeadBolt.Contracts;

namespace DeadBolt.Core;

/// <summary>
/// Always-active Emergency Exit Safeguard Coordinator:
///   - Mandatory safety timers for blocking/alarm modules
///   - Global emergency hotkey signal (Ctrl+Alt+Shift+U)
///   - RFC 6238 Offline TOTP verification (6-digit, 30s window, ±1 skew)
///   - Single-use hashed printed recovery codes
///   - Admin passphrase with growing exponential delay
///   - Safe Mode fallback detection (never locks user out in Safe Mode)
///   - BLE offline unlock HMAC challenge verifier
/// </summary>
public sealed partial class EmergencyExitCoordinator
{
    private const int Pbkdf2Iterations = 210_000;
    private readonly Lock _gate = new();
    private readonly string? _statePath;
    private byte[] _totpSecret;
    private byte[] _bleSharedSecret;
    private readonly HashSet<string> _recoveryCodeHashes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _safetyTimers = new(StringComparer.Ordinal);
    private byte[] _passphraseSalt = RandomNumberGenerator.GetBytes(16);
    private byte[] _passphraseHash;
    private int _failedPassphraseAttempts;
    private DateTimeOffset _passphraseLockedUntil = DateTimeOffset.MinValue;
    private volatile bool _emergencyTriggered;

    public const string EmergencyHotkeyLabel = "Ctrl+Alt+Shift+U";
    public static readonly TimeSpan MaxInputBlockDuration = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MaxAlarmDuration = TimeSpan.FromMinutes(10);

    public bool IsEmergencyExitRequested => _emergencyTriggered;
    public bool IsSafeMode { get; }
    public int RecoveryCodesRemaining { get { lock (_gate) return _recoveryCodeHashes.Count; } }

    public EmergencyExitCoordinator(
        byte[]? totpSecret = null,
        byte[]? bleSharedSecret = null,
        string initialAdminPassphrase = "change-me-admin",
        bool? forceSafeMode = null,
        string? statePath = null)
    {
        _statePath = statePath;
        _totpSecret = totpSecret ?? RandomNumberGenerator.GetBytes(20);
        _bleSharedSecret = bleSharedSecret ?? RandomNumberGenerator.GetBytes(32);
        _passphraseHash = Derive(initialAdminPassphrase, _passphraseSalt);
        IsSafeMode = forceSafeMode ?? DetectWindowsSafeMode();

        if (!TryLoadState() && _statePath is not null)
        {
            GenerateRecoveryCodes(10);
            PersistState();
        }
    }

    public event Action<string>? EmergencyTriggered;

    /// <summary>Triggers immediate release of every active safety-timed module.</summary>
    public void TriggerEmergencyExit(string reason)
    {
        _emergencyTriggered = true;
        List<CancellationTokenSource> toCancel;
        lock (_gate)
        {
            toCancel = [.. _safetyTimers.Values];
            _safetyTimers.Clear();
        }
        foreach (var cts in toCancel)
        {
            try { cts.Cancel(); cts.Dispose(); } catch { }
        }
        EmergencyTriggered?.Invoke(reason);
    }

    public void ClearEmergencyFlag() => _emergencyTriggered = false;

    /// <summary>Registers a mandatory safety timer that automatically invokes onExpire.</summary>
    public CancellationToken RegisterSafetyTimer(string moduleId, TimeSpan requestedDuration, TimeSpan maxAllowed, Action onExpire)
    {
        var clamped = requestedDuration <= TimeSpan.Zero || requestedDuration > maxAllowed
            ? maxAllowed
            : requestedDuration;

        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_safetyTimers.TryGetValue(moduleId, out var prev))
            {
                try { prev.Cancel(); prev.Dispose(); } catch { }
            }
            cts = new CancellationTokenSource();
            _safetyTimers[moduleId] = cts;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(clamped, cts.Token).ConfigureAwait(false);
                onExpire();
            }
            catch (OperationCanceledException) { }
            finally
            {
                lock (_gate)
                {
                    if (_safetyTimers.TryGetValue(moduleId, out var cur) && ReferenceEquals(cur, cts))
                    {
                        _safetyTimers.Remove(moduleId);
                    }
                }
            }
        });

        return cts.Token;
    }

    public void CancelSafetyTimer(string moduleId)
    {
        lock (_gate)
        {
            if (_safetyTimers.TryGetValue(moduleId, out var cts))
            {
                try { cts.Cancel(); cts.Dispose(); } catch { }
                _safetyTimers.Remove(moduleId);
            }
        }
    }

    // ===== Printed single-use recovery codes =====
    public string[] GenerateRecoveryCodes(int count = 10)
    {
        var codes = new string[count];
        lock (_gate)
        {
            _recoveryCodeHashes.Clear();
            for (var i = 0; i < count; i++)
            {
                var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToUpperInvariant();
                var formatted = $"DB-{raw[..4]}-{raw[4..]}";
                codes[i] = formatted;
                _recoveryCodeHashes.Add(HashCode(formatted));
            }
            PersistState();
        }
        return codes;
    }

    public bool RedeemRecoveryCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var hash = HashCode(code.Trim().ToUpperInvariant());
        lock (_gate)
        {
            if (!_recoveryCodeHashes.Remove(hash)) return false;
            PersistState();
        }
        TriggerEmergencyExit("recovery_code");
        return true;
    }

    // ===== Offline RFC 6238 TOTP (6 digits, 30s period, ±1 step window) =====
    public string ComputeTotp(DateTimeOffset utcNow, long stepOffset = 0)
    {
        var timestep = utcNow.ToUnixTimeSeconds() / 30 + stepOffset;
        Span<byte> counter = stackalloc byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counter[i] = (byte)(timestep & 0xFF);
            timestep >>= 8;
        }

        Span<byte> hmac = stackalloc byte[20];
        HMACSHA1.HashData(_totpSecret, counter, hmac);
        var offset = hmac[^1] & 0x0F;
        var bin = ((hmac[offset] & 0x7F) << 24)
                  | ((hmac[offset + 1] & 0xFF) << 16)
                  | ((hmac[offset + 2] & 0xFF) << 8)
                  | (hmac[offset + 3] & 0xFF);
        return (bin % 1_000_000).ToString("D6");
    }

    public bool VerifyTotp(string code, DateTimeOffset utcNow)
    {
        if (code is not { Length: 6 } || !code.All(char.IsAsciiDigit)) return false;
        var candidate = Encoding.UTF8.GetBytes(code);
        for (var skew = -1; skew <= 1; skew++)
        {
            var expected = Encoding.UTF8.GetBytes(ComputeTotp(utcNow, skew));
            if (CryptographicOperations.FixedTimeEquals(candidate, expected))
            {
                TriggerEmergencyExit("offline_totp");
                return true;
            }
        }
        return false;
    }

    // ===== BLE offline HMAC unlock challenge =====
    public string ComputeBleUnlockToken(string nonce)
    {
        var mac = HMACSHA256.HashData(_bleSharedSecret, Encoding.UTF8.GetBytes($"deadbolt-ble-unlock|{nonce}"));
        return Convert.ToBase64String(mac);
    }

    public bool VerifyBleUnlock(string nonce, string tokenBase64)
    {
        if (string.IsNullOrWhiteSpace(nonce) || string.IsNullOrWhiteSpace(tokenBase64)) return false;
        try
        {
            var expected = HMACSHA256.HashData(_bleSharedSecret, Encoding.UTF8.GetBytes($"deadbolt-ble-unlock|{nonce}"));
            var actual = Convert.FromBase64String(tokenBase64);
            if (CryptographicOperations.FixedTimeEquals(expected, actual))
            {
                TriggerEmergencyExit("ble_offline_unlock");
                return true;
            }
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    // ===== Admin passphrase with growing exponential delay =====
    public (bool Valid, int RetryAfterSeconds) VerifyAdminPassphrase(string passphrase, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_passphraseLockedUntil > nowUtc)
            {
                return (false, (int)Math.Ceiling((_passphraseLockedUntil - nowUtc).TotalSeconds));
            }
            var candidate = Derive(passphrase ?? string.Empty, _passphraseSalt);
            if (CryptographicOperations.FixedTimeEquals(candidate, _passphraseHash))
            {
                _failedPassphraseAttempts = 0;
                _passphraseLockedUntil = DateTimeOffset.MinValue;
                TriggerEmergencyExit("admin_passphrase");
                return (true, 0);
            }
            _failedPassphraseAttempts++;
            var delay = _failedPassphraseAttempts < 2
                ? 0
                : Math.Min(300, (int)Math.Pow(2, _failedPassphraseAttempts - 2) * 5);
            if (delay > 0) _passphraseLockedUntil = nowUtc.AddSeconds(delay);
            return (false, delay);
        }
    }

    private bool TryLoadState()
    {
        if (_statePath is null || !File.Exists(_statePath)) return false;
        try
        {
            var raw = File.ReadAllText(_statePath);
            var saved = JsonSerializer.Deserialize(raw, DeadBoltJsonContext.Default.PersistedEmergencyState);
            if (saved is null) return false;
            _totpSecret = Unprotect(Convert.FromBase64String(saved.TotpSecretProtectedB64));
            _bleSharedSecret = Unprotect(Convert.FromBase64String(saved.BleSecretProtectedB64));
            _passphraseSalt = Convert.FromBase64String(saved.PassphraseSaltB64);
            _passphraseHash = Convert.FromBase64String(saved.PassphraseHashB64);
            lock (_gate)
            {
                _recoveryCodeHashes.Clear();
                foreach (var h in saved.RecoveryCodeHashes) _recoveryCodeHashes.Add(h);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void PersistState()
    {
        if (_statePath is null) return;
        try
        {
            var dir = Path.GetDirectoryName(_statePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var dto = new PersistedEmergencyState(
                TotpSecretProtectedB64: Convert.ToBase64String(Protect(_totpSecret)),
                BleSecretProtectedB64: Convert.ToBase64String(Protect(_bleSharedSecret)),
                PassphraseSaltB64: Convert.ToBase64String(_passphraseSalt),
                PassphraseHashB64: Convert.ToBase64String(_passphraseHash),
                RecoveryCodeHashes: [.. _recoveryCodeHashes]);
            File.WriteAllText(_statePath, JsonSerializer.Serialize(dto, DeadBoltJsonContext.Default.PersistedEmergencyState));
        }
        catch { }
    }

    private static byte[] Protect(byte[] data) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Protect(data, optionalEntropy: null, DataProtectionScope.LocalMachine)
            : data;

    private static byte[] Unprotect(byte[] data) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Unprotect(data, optionalEntropy: null, DataProtectionScope.LocalMachine)
            : data;

    private static string HashCode(string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"db-rec|{code}")));

    private static byte[] Derive(string secret, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, 32);

    private static bool DetectWindowsSafeMode()
    {
        try
        {
            return NativeMethods.GetSystemMetrics(67 /* SM_CLEANBOOT */) != 0;
        }
        catch
        {
            return false;
        }
    }

    private static partial class NativeMethods
    {
        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial int GetSystemMetrics(int nIndex);
    }
}
