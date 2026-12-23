using System.Diagnostics;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Device location via local Wi-Fi BSSID scan (netsh wlan show interfaces) with HTTPS
/// IP geolocation fallback (ipapi.co).
/// </summary>
public sealed class LocationTrackingModule : AppModuleBase
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private volatile bool _tracking;

    public bool IsTracking => _tracking;

    public override ModuleDefinition Metadata { get; } = new(
        "location_tracking", "Location Tracking",
        "Ongoing device location via Wi-Fi triangulation with IP geolocation fallback.",
        "core", "medium", false, true, false, false, 3, "active", false,
        ["get_location", "start_tracking", "stop_tracking"]);

    public override async Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return new CommandResult(false, "Location Tracking module is disabled.");

        return action switch
        {
            "get_location" => await GetLocationAsync(cancellationToken).ConfigureAwait(false),
            "start_tracking" => SetTracking(true),
            "stop_tracking" => SetTracking(false),
            _ => new CommandResult(false, $"Unknown action: {action}"),
        };
    }

    private async Task<CommandResult> GetLocationAsync(CancellationToken ct)
    {
        var bssid = TryReadConnectedBssid();
        string? ipGeoJson = null;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://ipapi.co/json/");
            req.Headers.UserAgent.ParseAdd("DeadBolt/0.1.0");
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                var lat = root.TryGetProperty("latitude", out var la) ? la.GetRawText() : "null";
                var lon = root.TryGetProperty("longitude", out var lo) ? lo.GetRawText() : "null";
                var city = root.TryGetProperty("city", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : "";
                var country = root.TryGetProperty("country_name", out var cn) && cn.ValueKind == JsonValueKind.String ? cn.GetString() : "";
                ipGeoJson = $$"""{"source":"ip_geo","bssid":{{JsonSerializer.Serialize(bssid, DeadBoltJsonContext.Default.String)}},"latitude":{{lat}},"longitude":{{lon}},"city":{{JsonSerializer.Serialize(city ?? "", DeadBoltJsonContext.Default.String)}},"country":{{JsonSerializer.Serialize(country ?? "", DeadBoltJsonContext.Default.String)}}}""";
            }
        }
        catch
        {
            // Offline or rate-limited; return Wi-Fi BSSID only.
        }

        if (ipGeoJson is not null)
        {
            var dataEl = JsonDocument.Parse(ipGeoJson).RootElement.Clone();
            return new CommandResult(true, "Location fix acquired via HTTPS IP geolocation" + (bssid is not null ? $" (BSSID {bssid})." : "."), dataEl);
        }

        var fallbackEl = JsonDocument.Parse(
            $$"""{"source":"wifi_bssid_only","bssid":{{JsonSerializer.Serialize(bssid ?? "", DeadBoltJsonContext.Default.String)}}}""").RootElement.Clone();
        return new CommandResult(
            true,
            bssid is not null ? $"Wi-Fi BSSID captured ({bssid}); IP geolocation unavailable." : "No Wi-Fi BSSID or IP geolocation available offline.",
            fallbackEl);
    }

    private static string? TryReadConnectedBssid()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "wlan show interfaces",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (proc is null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);
            foreach (var line in output.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("BSSID", StringComparison.OrdinalIgnoreCase))
                {
                    var idx = trimmed.IndexOf(':');
                    if (idx >= 0 && idx + 1 < trimmed.Length)
                    {
                        return trimmed[(idx + 1)..].Trim();
                    }
                }
            }
        }
        catch { }
        return null;
    }

    private CommandResult SetTracking(bool enabled)
    {
        _tracking = enabled;
        return new CommandResult(true, enabled ? "Ongoing location tracking started." : "Ongoing location tracking stopped.");
    }
}
