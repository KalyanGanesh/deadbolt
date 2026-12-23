using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;
using Microsoft.Win32;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Real Windows webcam capture hook (100% Native AOT safe, zero external NuGet dependencies).
/// Enumerates DirectShow video input devices from the registry and grabs frames via avicap32.dll
/// (VFW/UVC bridge), returning SHA-256 digest, byte length, and optional capped inline base64.
/// Degrades cleanly on headless hosts or PCs without an attached camera.
/// </summary>
public sealed partial class WebcamCaptureModule : AppModuleBase
{
    private const string VideoInputCategoryKey =
        @"SOFTWARE\Classes\CLSID\{860BB310-5D01-11d0-BD3B-00A0C911CE86}\Instance";

    private const uint WM_USER = 0x0400;
    private const uint WM_CAP_DRIVER_CONNECT = WM_USER + 10;
    private const uint WM_CAP_DRIVER_DISCONNECT = WM_USER + 11;
    private const uint WM_CAP_SAVEDIB = WM_USER + 25;
    private const uint WM_CAP_GRAB_FRAME = WM_USER + 60;
    private const int MaxInlineBytes = 512 * 1024;

    public override ModuleDefinition Metadata { get; } = new(
        "webcam_capture", "Webcam Capture",
        "Remote photo, burst, short clip, and wrong-password attempt capture.",
        "core", "high", true, true, false, false, 3, "active", false,
        ["capture_photo", "capture_burst", "capture_clip", "list_cameras"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Webcam Capture module is disabled."));

        var includeBytes = payload.ValueKind == JsonValueKind.Object &&
                           payload.TryGetProperty("includeBytes", out var inc) &&
                           inc.ValueKind == JsonValueKind.True;

        return action switch
        {
            "list_cameras" => Task.FromResult(ListCameras()),
            "capture_photo" => Task.FromResult(CaptureFrames(frameCount: 1, includeBytes)),
            "capture_burst" => Task.FromResult(CaptureFrames(frameCount: 3, includeBytes)),
            "capture_clip" => Task.FromResult(CaptureFrames(frameCount: 5, includeBytes)),
            _ => Task.FromResult(new CommandResult(false, $"Unknown action: {action}")),
        };
    }

    /// <summary>Hook invoked by Windows failed-logon monitor when armed.</summary>
    public Task<CommandResult> OnWrongPasswordAttemptAsync(CancellationToken ct) =>
        IsEnabled
            ? ExecuteCommandAsync("capture_photo", default, ct)
            : Task.FromResult(new CommandResult(false, "Wrong-password capture skipped (module off)."));

    private static CommandResult ListCameras()
    {
        var count = CountRegisteredCameras();
        var data = JsonDocument.Parse($$"""{"cameraCount":{{count}}}""").RootElement.Clone();
        return new CommandResult(true, count > 0 ? $"Detected {count} video capture device(s)." : "No webcam detected on this host.", data);
    }

    private static CommandResult CaptureFrames(int frameCount, bool includeBytes)
    {
        var cameraCount = CountRegisteredCameras();
        if (!OperatingSystem.IsWindows())
        {
            var el = JsonDocument.Parse("""{"captured":false,"cameraCount":0,"reason":"non_windows"}""").RootElement.Clone();
            return new CommandResult(true, "Webcam capture skipped on non-Windows host.", el);
        }

        byte[]? frame = TryGrabSingleBmpFrame();
        if (frame is null)
        {
            var reason = cameraCount == 0 ? "no_camera" : "capture_unavailable";
            var el = JsonDocument.Parse($$"""{"captured":false,"cameraCount":{{cameraCount}},"requestedFrames":{{frameCount}},"reason":"{{reason}}"}""").RootElement.Clone();
            return new CommandResult(
                true,
                cameraCount == 0
                    ? $"No webcam attached (requested {frameCount} frame(s))."
                    : $"Detected {cameraCount} camera(s), but capture device is busy or unavailable in current session.",
                el);
        }

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(frame));
        var inlineB64 = includeBytes && frame.Length <= MaxInlineBytes
            ? Convert.ToBase64String(frame)
            : null;
        var json = inlineB64 is not null
            ? $$"""{"captured":true,"cameraCount":{{cameraCount}},"requestedFrames":{{frameCount}},"format":"bmp","byteLength":{{frame.Length}},"sha256":"{{sha256}}","dataBase64":"{{inlineB64}}"}"""
            : $$"""{"captured":true,"cameraCount":{{cameraCount}},"requestedFrames":{{frameCount}},"format":"bmp","byteLength":{{frame.Length}},"sha256":"{{sha256}}"}""";
        var dataEl = JsonDocument.Parse(json).RootElement.Clone();
        return new CommandResult(
            true,
            $"Captured webcam frame ({frame.Length} bytes, sha256:{sha256[..12]}…; {cameraCount} camera(s)).",
            dataEl);
    }

    private static int CountRegisteredCameras()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(VideoInputCategoryKey, writable: false);
            return key?.SubKeyCount ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    private static unsafe byte[]? TryGrabSingleBmpFrame()
    {
        nint hwnd = nint.Zero;
        string? tempPath = null;
        try
        {
            hwnd = NativeMethods.capCreateCaptureWindowW("DeadBoltCam", 0, 0, 0, 320, 240, nint.Zero, 0);
            if (hwnd == nint.Zero) return null;

            if (NativeMethods.SendMessageW(hwnd, WM_CAP_DRIVER_CONNECT, nint.Zero, nint.Zero) == nint.Zero)
                return null;

            try
            {
                NativeMethods.SendMessageW(hwnd, WM_CAP_GRAB_FRAME, nint.Zero, nint.Zero);
                tempPath = Path.Combine(Path.GetTempPath(), $"db-cam-{Guid.NewGuid():N}.bmp");
                fixed (char* pPath = tempPath)
                {
                    if (NativeMethods.SendMessageW(hwnd, WM_CAP_SAVEDIB, nint.Zero, (nint)pPath) == nint.Zero)
                        return null;
                }
                return File.Exists(tempPath) ? File.ReadAllBytes(tempPath) : null;
            }
            finally
            {
                NativeMethods.SendMessageW(hwnd, WM_CAP_DRIVER_DISCONNECT, nint.Zero, nint.Zero);
            }
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hwnd != nint.Zero) NativeMethods.DestroyWindow(hwnd);
            if (tempPath is not null)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }
    }

    private static partial class NativeMethods
    {
        [LibraryImport("avicap32.dll", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint capCreateCaptureWindowW(
            string lpszWindowName, uint dwStyle,
            int x, int y, int nWidth, int nHeight,
            nint hwndParent, int nID);

        [LibraryImport("user32.dll")]
        internal static partial nint SendMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DestroyWindow(nint hWnd);
    }
}
