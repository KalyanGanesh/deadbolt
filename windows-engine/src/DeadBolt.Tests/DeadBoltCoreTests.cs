using System.Text;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.Modules.Core;
using DeadBolt.Modules.Extras;
using DeadBolt.PluginSdk;
using NSec.Cryptography;
using Xunit;

namespace DeadBolt.Tests;

public sealed class DeadBoltCoreTests
{
    private sealed class TestContext : IModuleContext
    {
        public List<string> Logs { get; } = [];
        public bool IsEmergencyExitRequested => false;
        public void LogAudit(string actor, string source, string moduleId, string action, string result, JsonElement? details = null)
            => Logs.Add($"{moduleId}:{action}:{result}");
    }

    [Fact]
    public async Task IpcFraming_RoundTripsJsonFrame()
    {
        using var ms = new MemoryStream();
        await IpcFraming.WriteFrameAsync(ms, """{"kind":"request","id":"1","method":"get_status","params":{}}""", CancellationToken.None);
        ms.Position = 0;
        var decoded = await IpcFraming.ReadFrameAsync(ms, CancellationToken.None);
        Assert.Contains("get_status", decoded);
    }

    [Fact]
    public async Task IpcFraming_RejectsOversizedFrame()
    {
        using var ms = new MemoryStream();
        var huge = new string('x', DeadBoltConstants.MaxIpcFrameBytes + 16);
        await Assert.ThrowsAsync<InvalidOperationException>(() => IpcFraming.WriteFrameAsync(ms, huge, CancellationToken.None));
    }

    [Fact]
    public void AuditLogStore_DetectsTamperedHashChain()
    {
        var path = Path.Combine(Path.GetTempPath(), $"deadbolt-audit-{Guid.NewGuid():N}.jsonl");
        try
        {
            var store = new AuditLogStore(path);
            store.Append("system", "service", "service_core", "start", "ok");
            store.Append("user", "windows_ui", "screenshots", "enable_module", "ok");
            var ordered = store.GetRecent(10).Reverse().ToArray();
            Assert.True(AuditLogStore.VerifyChain(ordered));

            var tampered = ordered[0] with { Action = "tampered" };
            Assert.False(AuditLogStore.VerifyChain([tampered, ordered[1]]));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void PinAuthService_VerifiesAndAppliesBackoff()
    {
        var svc = new PinAuthService(storePath: null, initialDevPin: "4821");
        Assert.True(svc.Verify("4821").Valid);
        Assert.False(svc.Verify("0000").Valid);
        Assert.False(svc.Verify("0000").Valid);
        var locked = svc.Verify("0000");
        Assert.False(locked.Valid);
        Assert.True(locked.RetryAfterSeconds > 0);
    }

    [Fact]
    public void CommandVerifier_AcceptsValidSignatureAndRejectsReplay()
    {
        var algo = SignatureAlgorithm.Ed25519;
        using var key = Key.Create(algo);
        var pub = key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        var now = DateTimeOffset.UtcNow;
        using var payloadDoc = JsonDocument.Parse("{}");

        var unsigned = new SignedCommandEnvelope(
            1, Guid.NewGuid().ToString("D"), "pc-1", "android-1",
            "screenshots", "capture_screen", payloadDoc.RootElement.Clone(),
            "0123456789abcdef0123456789abcdef",
            now.ToString("O"), now.AddMinutes(1).ToString("O"),
            null, string.Empty);

        var sig = algo.Sign(key, Encoding.UTF8.GetBytes(CommandVerifier.BuildCanonicalPayload(unsigned)));
        var signed = unsigned with { Ed25519Signature = Convert.ToBase64String(sig) };

        var verifier = new CommandVerifier();
        var first = verifier.Verify(signed, "pc-1", pub, now);
        Assert.True(first.Ok, first.Reason);

        // Simulate Postgres timestamptz returning +00:00 instead of Z
        var pgFormatted = signed with
        {
            CommandId = Guid.NewGuid().ToString("D"),
            Nonce = "fedcba9876543210fedcba9876543210",
            IssuedAt = now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss+00:00"),
            ExpiresAt = now.AddMinutes(1).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss+00:00"),
        };
        var pgCanonical = CommandVerifier.BuildCanonicalPayload(pgFormatted);
        var pgSig = algo.Sign(key, Encoding.UTF8.GetBytes(
            pgCanonical.Replace("+00:00", "Z"))); // signed with Z, verified with +00:00
        Assert.True(verifier.Verify(pgFormatted with { Ed25519Signature = Convert.ToBase64String(pgSig) }, "pc-1", pub, now).Ok);

        var replay = verifier.Verify(signed, "pc-1", pub, now);
        Assert.False(replay.Ok);
        Assert.Contains("Replay", replay.Reason);
    }

    [Fact]
    public async Task ModuleRegistry_ProtectsFoundationAndDeferredHooks()
    {
        var ctx = new TestContext();
        var registry = new ModuleRegistry();
        await registry.StartDefaultsAsync(ctx, CancellationToken.None);

        var coreRes = await registry.SetEnabledAsync("tamper_protection", false, ctx, CancellationToken.None);
        Assert.False(coreRes.Ok);

        var defRes = await registry.SetEnabledAsync("panic_mode", true, ctx, CancellationToken.None);
        Assert.False(defRes.Ok);

        var toggleRes = await registry.SetEnabledAsync("webcam_capture", true, ctx, CancellationToken.None);
        Assert.True(toggleRes.Ok);
        Assert.True(toggleRes.State!.Enabled);
    }

    [Fact]
    public void EmergencyExit_VerifiesTotpRecoveryCodesBleAndPassphraseBackoff()
    {
        var emergency = new EmergencyExitCoordinator(initialAdminPassphrase: "strong-passphrase", forceSafeMode: false);
        var now = DateTimeOffset.UtcNow;

        // Offline RFC 6238 TOTP
        var totp = emergency.ComputeTotp(now);
        Assert.True(emergency.VerifyTotp(totp, now));
        Assert.False(emergency.VerifyTotp("000000", now));

        // Single-use printed recovery code burns after redemption
        var codes = emergency.GenerateRecoveryCodes(3);
        Assert.True(emergency.RedeemRecoveryCode(codes[0]));
        Assert.False(emergency.RedeemRecoveryCode(codes[0]));
        Assert.Equal(2, emergency.RecoveryCodesRemaining);

        // BLE offline unlock HMAC token
        var token = emergency.ComputeBleUnlockToken("nonce-123");
        Assert.True(emergency.VerifyBleUnlock("nonce-123", token));
        Assert.False(emergency.VerifyBleUnlock("nonce-123", "bad-token"));

        // Admin passphrase exponential delay
        Assert.True(emergency.VerifyAdminPassphrase("strong-passphrase", now).Valid);
        Assert.False(emergency.VerifyAdminPassphrase("wrong-1", now).Valid);
        var locked = emergency.VerifyAdminPassphrase("wrong-2", now);
        Assert.False(locked.Valid);
        Assert.True(locked.RetryAfterSeconds > 0);
    }

    [Fact]
    public async Task CoreModules_EnforceSafeModeAndForceVolumeOnAlarm()
    {
        var ctx = new TestContext();
        var safeEmergency = new EmergencyExitCoordinator(forceSafeMode: true);
        var inputBlock = new InputBlockModule(safeEmergency);
        await inputBlock.StartAsync(ctx, CancellationToken.None);
        var blockedInSafe = await inputBlock.ExecuteCommandAsync("block_input", default, CancellationToken.None);
        Assert.False(blockedInSafe.Ok);

        var audio = new AudioControlModule();
        await audio.StartAsync(ctx, CancellationToken.None);
        await audio.ExecuteCommandAsync("mute", default, CancellationToken.None);
        Assert.True(audio.IsMuted);

        var alarm = new LoudAlarmModule(safeEmergency, audio);
        await alarm.StartAsync(ctx, CancellationToken.None);
        using var silentPayload = JsonDocument.Parse("""{"durationSeconds":10,"silentTest":true}""");
        var res = await alarm.ExecuteCommandAsync("start_alarm", silentPayload.RootElement, CancellationToken.None);
        Assert.True(res.Ok);
        Assert.False(audio.IsMuted);
        Assert.Equal(100, audio.VolumePercent);
        alarm.StopAlarm("test_done");

        var lockStateDir = Path.Combine(Path.GetTempPath(), $"deadbolt-lock-{Guid.NewGuid():N}");
        var lockMsg = new LockMessageModule(safeEmergency, stateDir: lockStateDir);
        await lockMsg.StartAsync(ctx, CancellationToken.None);
        // Without banner: must NOT arm banner or flag
        using var noBannerPayload = JsonDocument.Parse("""{"withBanner":false,"lockNow":false}""");
        Assert.True((await lockMsg.ExecuteCommandAsync("show_message", noBannerPayload.RootElement, CancellationToken.None)).Ok);
        Assert.Null(lockMsg.ActiveMessage);
        Assert.False(lockMsg.IsBannerArmed);
        // With banner: must arm banner and flag
        using var withBannerPayload = JsonDocument.Parse("""{"withBanner":true,"message":"Test banner","lockNow":false}""");
        var lockRes = await lockMsg.ExecuteCommandAsync("show_message", withBannerPayload.RootElement, CancellationToken.None);
        Assert.True(lockRes.Ok);
        Assert.Equal("Test banner", lockMsg.ActiveMessage);
        Assert.True(lockMsg.IsBannerArmed);
        // Emergency exit must clear active lock banner and flag
        safeEmergency.TriggerEmergencyExit("test_clear");
        Assert.Null(lockMsg.ActiveMessage);
        Assert.False(lockMsg.IsBannerArmed);
        Assert.True((await lockMsg.ExecuteCommandAsync("clear_message", default, CancellationToken.None)).Ok);
        if (Directory.Exists(lockStateDir)) Directory.Delete(lockStateDir, recursive: true);

        var shot = new ScreenshotsModule();
        await shot.StartAsync(ctx, CancellationToken.None);
        var shotRes = await shot.ExecuteCommandAsync("capture_screen", default, CancellationToken.None);
        Assert.True(shotRes.Ok);

        var cam = new WebcamCaptureModule();
        await cam.StartAsync(ctx, CancellationToken.None);
        Assert.True((await cam.ExecuteCommandAsync("list_cameras", default, CancellationToken.None)).Ok);
        Assert.True((await cam.ExecuteCommandAsync("capture_photo", default, CancellationToken.None)).Ok);
    }

    [Fact]
    public async Task ExtrasModules_EnforceDoubleConfirmWipeAndUrlAllowList()
    {
        var ctx = new TestContext();
        var wipe = new RemoteWipeModule();
        await wipe.StartAsync(ctx, CancellationToken.None);
        var premature = await wipe.ExecuteCommandAsync("confirm_wipe", default, CancellationToken.None);
        Assert.False(premature.Ok);
        var prep = await wipe.ExecuteCommandAsync("prepare_wipe", default, CancellationToken.None);
        Assert.True(prep.Ok);

        var launch = new RemoteLaunchModule();
        await launch.StartAsync(ctx, CancellationToken.None);
        using var badUrl = JsonDocument.Parse("""{"url":"javascript:alert(1)"}""");
        Assert.False((await launch.ExecuteCommandAsync("open_url", badUrl.RootElement, CancellationToken.None)).Ok);
        using var goodUrl = JsonDocument.Parse("""{"url":"https://deadbolt.app"}""");
        Assert.True((await launch.ExecuteCommandAsync("open_url", goodUrl.RootElement, CancellationToken.None)).Ok);

        var sampler = new SystemTelemetrySampler();
        var s1 = sampler.Sample(10);
        Assert.InRange(s1.RamPercent, 0, 100);

        var sysMon = new SystemMonitorModule();
        await sysMon.StartAsync(ctx, CancellationToken.None);
        Assert.True((await sysMon.ExecuteCommandAsync("snapshot", default, CancellationToken.None)).Ok);
        Assert.True((await sysMon.ExecuteCommandAsync("list_processes", default, CancellationToken.None)).Ok);

        var media = new MediaControlModule();
        await media.StartAsync(ctx, CancellationToken.None);
        Assert.True((await media.ExecuteCommandAsync("play_pause", default, CancellationToken.None)).Ok);
    }

    [Fact]
    public async Task SupabaseRelay_BuildsWebSocketUriAndRoutesCommands()
    {
        var wsUri = SupabaseRelayClient.BuildRealtimeWebSocketUri("https://example.supabase.co/", "sb_publishable_test");
        Assert.Equal("wss", wsUri.Scheme);
        Assert.Equal("/realtime/v1/websocket", wsUri.AbsolutePath);
        Assert.Contains("apikey=sb_publishable_test", wsUri.Query);
        Assert.Contains("vsn=1.0.0", wsUri.Query);

        using var relay = new SupabaseRelayClient(statePath: null);
        Assert.False(string.IsNullOrWhiteSpace(relay.Ed25519PublicKeyBase64));
        var rawPub = Convert.FromBase64String(relay.Ed25519PublicKeyBase64);
        Assert.Equal(32, rawPub.Length);

        var ctx = new TestContext();
        var registry = new ModuleRegistry();
        await registry.StartDefaultsAsync(ctx, CancellationToken.None);
        var deferred = await registry.ExecuteCommandAsync("panic_mode", "trigger", default, CancellationToken.None);
        Assert.False(deferred.Ok);
        Assert.Contains("deferred", deferred.Message);
    }

    [Fact]
    public void OtaUpdateService_VerifiesCanonicalEd25519ManifestAndRejectsTamper()
    {
        using var key = Key.Create(SignatureAlgorithm.Ed25519);
        var rawPub = key.PublicKey.Export(KeyBlobFormat.RawPublicKey);

        var unsignedJson = """{"releaseNotesUrl":"https://github.com/KalyanGanesh/deadbolt/releases/tag/v0.2.0","manifestVersion":1,"channel":"stable","publishedAt":"2026-12-23T00:00:00Z","artifacts":[]}""";
        using var doc = JsonDocument.Parse(unsignedJson);
        var canonical = OtaUpdateService.CanonicalizeJson(doc.RootElement);
        Assert.StartsWith("""{"artifacts":[],"channel":"stable","manifestVersion":1,""", canonical);

        var sig = SignatureAlgorithm.Ed25519.Sign(key, Encoding.UTF8.GetBytes(canonical));
        var signedJson = $$"""{"manifestVersion":1,"channel":"stable","publishedAt":"2026-12-23T00:00:00Z","releaseNotesUrl":"https://github.com/KalyanGanesh/deadbolt/releases/tag/v0.2.0","artifacts":[],"ed25519Signature":"{{Convert.ToBase64String(sig)}}"}""";
        Assert.True(OtaUpdateService.VerifyManifestJson(signedJson, rawPub));

        var tamperedJson = signedJson.Replace("\"stable\"", "\"canary\"");
        Assert.False(OtaUpdateService.VerifyManifestJson(tamperedJson, rawPub));

        Assert.True(OtaUpdateService.IsNewerVersion("0.2.0", "0.1.0"));
        Assert.False(OtaUpdateService.IsNewerVersion("0.2.0", "0.2.0"));
        Assert.Equal(32, OtaUpdateService.ExtractRawEd25519PublicKey(OtaUpdateService.DefaultReleasePublicKeySpkiB64).Length);

        var tempDir = Path.Combine(Path.GetTempPath(), $"deadbolt-ota-cfg-{Guid.NewGuid():N}");
        try
        {
            var cfgPath = Path.Combine(tempDir, "updater.json");
            using var svc = new OtaUpdateService(Path.Combine(tempDir, "ui-active"), configPath: cfgPath);
            Assert.Equal("http://127.0.0.1:8787", svc.GetConfig().ServerUrl);
            var (ok, _, updated) = svc.SetServerUrl("http://192.168.1.50:8787/manifest.json");
            Assert.True(ok);
            Assert.Equal("http://192.168.1.50:8787", updated.ServerUrl);
            Assert.Equal("http://192.168.1.50:8787/manifest.json", updated.ManifestUrl);

            using var reloaded = new OtaUpdateService(Path.Combine(tempDir, "ui-active"), configPath: cfgPath);
            Assert.Equal("http://192.168.1.50:8787", reloaded.GetConfig().ServerUrl);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Persistence_SavesAndReloadsNoncesAndEmergencyState()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"deadbolt-persist-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var emPath = Path.Combine(dir, "emergency.json");
            var em1 = new EmergencyExitCoordinator(initialAdminPassphrase: "persist-pass", forceSafeMode: false, statePath: emPath);
            var totp1 = em1.ComputeTotp(DateTimeOffset.UtcNow);
            Assert.Equal(10, em1.RecoveryCodesRemaining);

            // Reload from disk: TOTP secret & passphrase must match
            var em2 = new EmergencyExitCoordinator(forceSafeMode: false, statePath: emPath);
            Assert.True(em2.VerifyTotp(totp1, DateTimeOffset.UtcNow));
            Assert.True(em2.VerifyAdminPassphrase("persist-pass", DateTimeOffset.UtcNow).Valid);

            // Reloaded CommandVerifier must reject replayed nonce across restarts
            var noncePath = Path.Combine(dir, "nonces.json");
            using var key = Key.Create(SignatureAlgorithm.Ed25519);
            var pub = key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
            var now = DateTimeOffset.UtcNow;
            using var doc = JsonDocument.Parse("{}");
            var unsigned = new SignedCommandEnvelope(
                1, Guid.NewGuid().ToString("D"), "pc-1", "android-1",
                "screenshots", "capture_screen", doc.RootElement.Clone(),
                "abcdef0123456789abcdef0123456789",
                now.ToString("O"), now.AddMinutes(5).ToString("O"),
                null, string.Empty);
            var sig = SignatureAlgorithm.Ed25519.Sign(key, Encoding.UTF8.GetBytes(CommandVerifier.BuildCanonicalPayload(unsigned)));
            var signed = unsigned with { Ed25519Signature = Convert.ToBase64String(sig) };

            var v1 = new CommandVerifier(noncePath);
            Assert.True(v1.Verify(signed, "pc-1", pub, now).Ok);

            var v2 = new CommandVerifier(noncePath);
            var replay = v2.Verify(signed, "pc-1", pub, now);
            Assert.False(replay.Ok);
            Assert.Contains("Replay", replay.Reason);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
