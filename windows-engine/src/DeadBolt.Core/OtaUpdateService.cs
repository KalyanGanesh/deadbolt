using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeadBolt.Contracts;
using NSec.Cryptography;

namespace DeadBolt.Core;

/// <summary>
/// Ed25519-verified OTA checker and atomic WebView2 UI hot-patch updater.
/// Matches canonical JSON signing in ota/verify-manifest.mjs (100% Native AOT safe).
/// </summary>
public sealed class OtaUpdateService : IDisposable
{
    public const string DefaultManifestUrl =
        "https://github.com/KalyanGanesh/deadbolt/releases/latest/download/manifest.json";

    /// <summary>Committed release public key from ota/public-keys/ota-release.pub.pem (SPKI DER base64).</summary>
    public const string DefaultReleasePublicKeySpkiB64 =
        "MCowBQYDK2VwAyEAuk5VnO/ecfrC9yfOiT6yy24y1ohp3ojUQA5atyZvcVM=";

    private static readonly byte[] Ed25519SpkiPrefix =
    [
        0x30, 0x2a, 0x30, 0x05, 0x06, 0x03, 0x2b, 0x65, 0x70, 0x03, 0x21, 0x00,
    ];

    private readonly string _uiActiveDir;
    private readonly string _stagingRoot;
    private readonly string _manifestUrl;
    private readonly byte[] _rawPublicKey;
    private readonly HttpClient _http;
    private readonly SignatureAlgorithm _ed25519 = SignatureAlgorithm.Ed25519;

    public OtaUpdateService(
        string uiActiveDir,
        string? manifestUrl = null,
        string? publicKeySpkiB64 = null,
        HttpClient? httpClient = null)
    {
        _uiActiveDir = uiActiveDir;
        _stagingRoot = Path.Combine(Path.GetDirectoryName(uiActiveDir) ?? uiActiveDir, "ota-staging");
        _manifestUrl = manifestUrl ?? DefaultManifestUrl;
        _rawPublicKey = ExtractRawEd25519PublicKey(publicKeySpkiB64 ?? DefaultReleasePublicKeySpkiB64);
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
    }

    public static byte[] ExtractRawEd25519PublicKey(string spkiBase64)
    {
        var der = Convert.FromBase64String(spkiBase64.Trim());
        if (der.Length == 32) return der;
        if (der.Length == 44 && der.AsSpan(0, 12).SequenceEqual(Ed25519SpkiPrefix))
        {
            return der[12..];
        }
        throw new ArgumentException("Unsupported Ed25519 public key format.");
    }

    /// <summary>
    /// Verifies an Ed25519-signed OTA manifest JSON string using the exact canonicalization
    /// algorithm implemented in ota/verify-manifest.mjs (sorted object keys, compact JSON,
    /// ed25519Signature excluded from signed payload).
    /// </summary>
    public static bool VerifyManifestJson(string rawJson, ReadOnlySpan<byte> rawEd25519PublicKey)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            if (!doc.RootElement.TryGetProperty("ed25519Signature", out var sigProp) ||
                sigProp.ValueKind != JsonValueKind.String)
            {
                return false;
            }
            var sig = Convert.FromBase64String(sigProp.GetString()!);
            var canonical = CanonicalizeJson(doc.RootElement, excludeProperty: "ed25519Signature");
            var payloadBytes = Encoding.UTF8.GetBytes(canonical);

            var pubKey = PublicKey.Import(SignatureAlgorithm.Ed25519, rawEd25519PublicKey, KeyBlobFormat.RawPublicKey);
            return SignatureAlgorithm.Ed25519.Verify(pubKey, payloadBytes, sig);
        }
        catch
        {
            return false;
        }
    }

    public static string CanonicalizeJson(JsonElement element, string? excludeProperty = null)
    {
        var sb = new StringBuilder();
        WriteCanonical(element, sb, excludeProperty);
        return sb.ToString();
    }

    private static void WriteCanonical(JsonElement el, StringBuilder sb, string? excludeRootKey)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var props = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
                foreach (var p in el.EnumerateObject())
                {
                    if (excludeRootKey is not null && string.Equals(p.Name, excludeRootKey, StringComparison.Ordinal))
                        continue;
                    props[p.Name] = p.Value;
                }
                sb.Append('{');
                var first = true;
                foreach (var kv in props)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(JsonSerializer.Serialize(kv.Key, DeadBoltJsonContext.Default.String));
                    sb.Append(':');
                    WriteCanonical(kv.Value, sb, excludeRootKey: null);
                }
                sb.Append('}');
                break;
            }
            case JsonValueKind.Array:
            {
                sb.Append('[');
                var first = true;
                foreach (var item in el.EnumerateArray())
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteCanonical(item, sb, excludeRootKey: null);
                }
                sb.Append(']');
                break;
            }
            default:
                sb.Append(el.GetRawText());
                break;
        }
    }

    public static bool IsNewerVersion(string candidate, string current)
    {
        var c1 = ParseCoreSemVer(candidate);
        var c2 = ParseCoreSemVer(current);
        return c1 > c2;
    }

    private static Version ParseCoreSemVer(string raw)
    {
        var clean = raw.Trim().TrimStart('v', 'V');
        var dashIdx = clean.IndexOf('-');
        if (dashIdx >= 0) clean = clean[..dashIdx];
        return Version.TryParse(clean, out var v) ? v : new Version(0, 0, 0);
    }

    public async Task<OtaCheckResultDto> CheckForUpdatesAsync(
        string currentCoreVersion, string currentUiVersion, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, _manifestUrl);
            req.Headers.UserAgent.ParseAdd($"DeadBolt/{currentCoreVersion}");
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new OtaCheckResultDto(
                    false, false, currentCoreVersion, currentUiVersion, null, null, false, false, null, null, null,
                    $"Could not reach OTA feed ({(int)resp.StatusCode}).");
            }

            var rawJson = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!VerifyManifestJson(rawJson, _rawPublicKey))
            {
                return new OtaCheckResultDto(
                    true, false, currentCoreVersion, currentUiVersion, null, null, false, false, null, null, null,
                    "OTA manifest rejected: invalid Ed25519 signature.");
            }

            var manifest = JsonSerializer.Deserialize(rawJson, DeadBoltJsonContext.Default.OtaManifestDto);
            if (manifest is null || manifest.Artifacts is null)
            {
                return new OtaCheckResultDto(
                    true, true, currentCoreVersion, currentUiVersion, null, null, false, false, null, null, null,
                    "OTA manifest is empty.");
            }

            var uiArt = manifest.Artifacts.FirstOrDefault(a => a.Kind == "windows_ui_patch");
            var msiArt = manifest.Artifacts.FirstOrDefault(a => a.Kind == "windows_msi");
            var uiNewer = uiArt is not null && IsNewerVersion(uiArt.Version, currentUiVersion);
            var msiNewer = msiArt is not null && IsNewerVersion(msiArt.Version, currentCoreVersion);

            var msg = (uiNewer || msiNewer)
                ? $"Verified update available (UI: {uiArt?.Version ?? "—"}, MSI: {msiArt?.Version ?? "—"})."
                : "DeadBolt is up to date (manifest Ed25519 signature verified).";

            return new OtaCheckResultDto(
                true, true, currentCoreVersion, currentUiVersion,
                uiArt?.Version, msiArt?.Version,
                uiNewer, msiNewer,
                manifest.ReleaseNotesUrl, uiArt, msiArt, msg);
        }
        catch (Exception ex)
        {
            return new OtaCheckResultDto(
                false, false, currentCoreVersion, currentUiVersion, null, null, false, false, null, null, null,
                $"OTA check failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Downloads, SHA-256 verifies, extracts, and atomically swaps a signed UI hot-patch zip
    /// into uiActiveDir with automatic backup rollback if index.html is missing.
    /// </summary>
    public async Task<OtaApplyResultDto> ApplyUiHotPatchAsync(
        string currentCoreVersion, string currentUiVersion, CancellationToken ct)
    {
        var check = await CheckForUpdatesAsync(currentCoreVersion, currentUiVersion, ct).ConfigureAwait(false);
        if (!check.SignatureValid || check.UiArtifact is null)
            return new OtaApplyResultDto(false, null, null, check.Message);

        var art = check.UiArtifact;
        if (!string.IsNullOrWhiteSpace(art.MinCoreVersion) && IsNewerVersion(art.MinCoreVersion, currentCoreVersion))
        {
            return new OtaApplyResultDto(
                false, null, null,
                $"UI patch v{art.Version} requires core v{art.MinCoreVersion} (current: v{currentCoreVersion}). Download the MSI instead.");
        }

        Directory.CreateDirectory(_stagingRoot);
        var zipPath = Path.Combine(_stagingRoot, $"ui-{art.Version}.zip");
        var extractDir = Path.Combine(_stagingRoot, $"ui-{art.Version}-extract");
        var backupDir = Path.Combine(_stagingRoot, "ui-prev-backup");

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, art.Url);
            req.Headers.UserAgent.ParseAdd($"DeadBolt/{currentCoreVersion}");
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            await using (var fs = File.Create(zipPath))
            {
                await resp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
            }

            var actualSha = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(zipPath)));
            if (!string.Equals(actualSha, art.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return new OtaApplyResultDto(false, null, null, "UI patch SHA-256 checksum mismatch; aborted.");
            }

            if (Directory.Exists(extractDir)) Directory.Delete(extractDir, recursive: true);
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

            if (!File.Exists(Path.Combine(extractDir, "index.html")))
            {
                return new OtaApplyResultDto(false, null, null, "UI patch archive missing index.html; aborted.");
            }

            // Atomic swap with rollback backup
            var parentDir = Path.GetDirectoryName(_uiActiveDir);
            if (!string.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);

            if (Directory.Exists(backupDir)) Directory.Delete(backupDir, recursive: true);
            if (Directory.Exists(_uiActiveDir)) Directory.Move(_uiActiveDir, backupDir);
            Directory.Move(extractDir, _uiActiveDir);
            File.WriteAllText(Path.Combine(_uiActiveDir, ".version"), art.Version);

            return new OtaApplyResultDto(
                true, art.Version, _uiActiveDir,
                $"UI hot-patch v{art.Version} verified and swapped. Reload Control Panel to activate.");
        }
        catch (Exception ex)
        {
            if (!Directory.Exists(_uiActiveDir) && Directory.Exists(backupDir))
            {
                try { Directory.Move(backupDir, _uiActiveDir); } catch { }
            }
            return new OtaApplyResultDto(false, null, null, $"UI hot-patch failed: {ex.Message}");
        }
        finally
        {
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
        }
    }

    public void Dispose() => _http.Dispose();
}
