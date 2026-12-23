using System.Runtime.InteropServices;

namespace DeadBolt.Modules.Core;

/// <summary>
/// AOT-safe, zero-reflection WASAPI master audio controller using raw COM vtable calls
/// against IMMDeviceEnumerator -> IMMDevice -> IAudioEndpointVolume.
/// Gracefully returns false on headless servers / CI runners with no audio endpoint.
/// </summary>
internal static unsafe partial class WindowsAudioEndpoint
{
    private const uint CLSCTX_ALL = 0x17;
    private const int eRender = 0;
    private const int eConsole = 0;
    private const uint COINIT_MULTITHREADED = 0x0;
    private const int S_OK = 0;
    private const int S_FALSE = 1;

    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly Guid IidIAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    public static bool TrySetMasterVolumeScalar(float scalar01)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var clamped = Math.Clamp(scalar01, 0f, 1f);
        return WithEndpointVolume(ep =>
        {
            var vtable = *(nint**)ep;
            var setLevel = (delegate* unmanaged[Stdcall]<nint, float, Guid*, int>)vtable[7];
            var eventCtx = Guid.Empty;
            return setLevel(ep, clamped, &eventCtx) >= 0;
        });
    }

    public static bool TryGetMasterVolumeScalar(out float scalar01)
    {
        scalar01 = 0f;
        if (!OperatingSystem.IsWindows()) return false;
        float captured = 0f;
        var ok = WithEndpointVolume(ep =>
        {
            var vtable = *(nint**)ep;
            var getLevel = (delegate* unmanaged[Stdcall]<nint, float*, int>)vtable[9];
            float level = 0f;
            var hr = getLevel(ep, &level);
            if (hr >= 0) { captured = level; return true; }
            return false;
        });
        scalar01 = captured;
        return ok;
    }

    public static bool TrySetMute(bool muted)
    {
        if (!OperatingSystem.IsWindows()) return false;
        return WithEndpointVolume(ep =>
        {
            var vtable = *(nint**)ep;
            var setMute = (delegate* unmanaged[Stdcall]<nint, int, Guid*, int>)vtable[14];
            var eventCtx = Guid.Empty;
            return setMute(ep, muted ? 1 : 0, &eventCtx) >= 0;
        });
    }

    public static bool TryGetMute(out bool muted)
    {
        muted = false;
        if (!OperatingSystem.IsWindows()) return false;
        bool captured = false;
        var ok = WithEndpointVolume(ep =>
        {
            var vtable = *(nint**)ep;
            var getMute = (delegate* unmanaged[Stdcall]<nint, int*, int>)vtable[15];
            int val = 0;
            var hr = getMute(ep, &val);
            if (hr >= 0) { captured = val != 0; return true; }
            return false;
        });
        muted = captured;
        return ok;
    }

    private static bool WithEndpointVolume(Func<nint, bool> action)
    {
        int coHr = CoInitializeEx(nint.Zero, COINIT_MULTITHREADED);
        bool mustUninit = coHr is S_OK or S_FALSE;
        nint enumerator = nint.Zero;
        nint device = nint.Zero;
        nint endpoint = nint.Zero;

        try
        {
            var clsid = ClsidMMDeviceEnumerator;
            var iidEnum = IidIMMDeviceEnumerator;
            if (CoCreateInstance(&clsid, nint.Zero, CLSCTX_ALL, &iidEnum, &enumerator) < 0 || enumerator == nint.Zero)
                return false;

            var enumVtable = *(nint**)enumerator;
            var getDefaultEndpoint = (delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)enumVtable[4];
            if (getDefaultEndpoint(enumerator, eRender, eConsole, &device) < 0 || device == nint.Zero)
                return false;

            var devVtable = *(nint**)device;
            var activate = (delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)devVtable[3];
            var iidEp = IidIAudioEndpointVolume;
            if (activate(device, &iidEp, CLSCTX_ALL, nint.Zero, &endpoint) < 0 || endpoint == nint.Zero)
                return false;

            return action(endpoint);
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseCom(endpoint);
            ReleaseCom(device);
            ReleaseCom(enumerator);
            if (mustUninit) CoUninitialize();
        }
    }

    private static void ReleaseCom(nint ptr)
    {
        if (ptr == nint.Zero) return;
        var vtable = *(nint**)ptr;
        var release = (delegate* unmanaged[Stdcall]<nint, uint>)vtable[2];
        release(ptr);
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint pvReserved, uint dwCoInit);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        Guid* rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        Guid* riid,
        nint* ppv);
}
