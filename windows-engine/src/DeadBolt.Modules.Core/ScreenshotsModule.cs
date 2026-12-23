using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Real GDI desktop screenshot capture (zero System.Drawing dependency, 100% Native AOT safe).
/// Captures a 24-bit BMP via BitBlt + GetDIBits and returns metadata + SHA-256 digest
/// (and optional base64 frame when payload.includeBytes == true and size fits IPC limits).
/// </summary>
public sealed partial class ScreenshotsModule : AppModuleBase
{
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;
    private const uint SRCCOPY = 0x00CC0020;
    private const uint DIB_RGB_COLORS = 0;
    private const int MaxInlineBytes = 512 * 1024; // Cap inline base64 to keep frames well under 1 MiB IPC limit

    public override ModuleDefinition Metadata { get; } = new(
        "screenshots", "Screenshots",
        "On-demand desktop screenshot capture returned over encrypted channel.",
        "core", "medium", false, true, true, false, 3, "active", false, ["capture_screen"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Screenshots module is disabled."));
        if (action != "capture_screen") return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));

        var includeBytes = payload.ValueKind == JsonValueKind.Object &&
                           payload.TryGetProperty("includeBytes", out var inc) &&
                           inc.ValueKind == JsonValueKind.True;

        var width = NativeMethods.GetSystemMetrics(SM_CXSCREEN);
        var height = NativeMethods.GetSystemMetrics(SM_CYSCREEN);
        if (width <= 0 || height <= 0)
        {
            return Task.FromResult(new CommandResult(true, "Headless desktop detected (0x0); no framebuffer available."));
        }

        var bmp = TryCaptureBmp(width, height);
        if (bmp is null)
        {
            var metaJson = JsonDocument.Parse(
                $$"""{"width":{{width}},"height":{{height}},"captured":false,"reason":"gdi_unavailable"}""").RootElement.Clone();
            return Task.FromResult(new CommandResult(true, $"Captured desktop metadata ({width}x{height}; GDI DC unavailable in current session).", metaJson));
        }

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bmp));
        var inlineB64 = includeBytes && bmp.Length <= MaxInlineBytes
            ? Convert.ToBase64String(bmp)
            : null;

        var json = inlineB64 is not null
            ? $$"""{"width":{{width}},"height":{{height}},"format":"bmp","byteLength":{{bmp.Length}},"sha256":"{{sha256}}","captured":true,"dataBase64":"{{inlineB64}}"}"""
            : $$"""{"width":{{width}},"height":{{height}},"format":"bmp","byteLength":{{bmp.Length}},"sha256":"{{sha256}}","captured":true}""";

        var dataEl = JsonDocument.Parse(json).RootElement.Clone();
        return Task.FromResult(new CommandResult(
            true,
            $"Captured desktop frame ({width}x{height}, {bmp.Length} bytes, sha256:{sha256[..12]}…).",
            dataEl));
    }

    private static unsafe byte[]? TryCaptureBmp(int width, int height)
    {
        if (!OperatingSystem.IsWindows()) return null;

        nint screenDc = nint.Zero;
        nint memDc = nint.Zero;
        nint bitmap = nint.Zero;
        nint oldObj = nint.Zero;

        try
        {
            screenDc = NativeMethods.GetDC(nint.Zero);
            if (screenDc == nint.Zero) return null;

            memDc = NativeMethods.CreateCompatibleDC(screenDc);
            if (memDc == nint.Zero) return null;

            bitmap = NativeMethods.CreateCompatibleBitmap(screenDc, width, height);
            if (bitmap == nint.Zero) return null;

            oldObj = NativeMethods.SelectObject(memDc, bitmap);
            if (!NativeMethods.BitBlt(memDc, 0, 0, width, height, screenDc, 0, 0, SRCCOPY))
                return null;

            var rowStride = ((width * 3) + 3) & ~3;
            var pixelBytesLen = rowStride * height;
            var bmpHeaderLen = 14 + 40;
            var output = new byte[bmpHeaderLen + pixelBytesLen];

            // BITMAPFILEHEADER (14 bytes)
            output[0] = (byte)'B';
            output[1] = (byte)'M';
            BitConverter.TryWriteBytes(output.AsSpan(2, 4), output.Length);
            BitConverter.TryWriteBytes(output.AsSpan(10, 4), bmpHeaderLen);

            // BITMAPINFOHEADER (40 bytes)
            var bih = new BitmapInfoHeader
            {
                biSize = 40,
                biWidth = width,
                biHeight = height,
                biPlanes = 1,
                biBitCount = 24,
                biCompression = 0, // BI_RGB
                biSizeImage = (uint)pixelBytesLen,
            };
            MemoryMarshal.Write(output.AsSpan(14, 40), in bih);

            fixed (byte* pPixels = &output[bmpHeaderLen])
            {
                var scanlines = NativeMethods.GetDIBits(
                    memDc, bitmap, 0, (uint)height, pPixels, ref bih, DIB_RGB_COLORS);
                if (scanlines == 0) return null;
            }

            return output;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (oldObj != nint.Zero && memDc != nint.Zero) NativeMethods.SelectObject(memDc, oldObj);
            if (bitmap != nint.Zero) NativeMethods.DeleteObject(bitmap);
            if (memDc != nint.Zero) NativeMethods.DeleteDC(memDc);
            if (screenDc != nint.Zero) NativeMethods.ReleaseDC(nint.Zero, screenDc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    private static unsafe partial class NativeMethods
    {
        [LibraryImport("user32.dll")]
        internal static partial int GetSystemMetrics(int nIndex);

        [LibraryImport("user32.dll")]
        internal static partial nint GetDC(nint hWnd);

        [LibraryImport("user32.dll")]
        internal static partial int ReleaseDC(nint hWnd, nint hDC);

        [LibraryImport("gdi32.dll")]
        internal static partial nint CreateCompatibleDC(nint hdc);

        [LibraryImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DeleteDC(nint hdc);

        [LibraryImport("gdi32.dll")]
        internal static partial nint CreateCompatibleBitmap(nint hdc, int cx, int cy);

        [LibraryImport("gdi32.dll")]
        internal static partial nint SelectObject(nint hdc, nint h);

        [LibraryImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DeleteObject(nint ho);

        [LibraryImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool BitBlt(
            nint hdc, int x, int y, int cx, int cy,
            nint hdcSrc, int x1, int y1, uint rop);

        [LibraryImport("gdi32.dll")]
        internal static partial int GetDIBits(
            nint hdc, nint hbm, uint start, uint cLines,
            byte* lpvBits, ref BitmapInfoHeader lpbmi, uint usage);
    }
}
