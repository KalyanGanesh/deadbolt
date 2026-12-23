using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using DeadBolt.Contracts;

namespace DeadBolt.Core;

/// <summary>
/// AOT-safe real Windows CPU, RAM, Network Rx/Tx, and AC Power/Battery sampler
/// using Win32 GetSystemTimes, GlobalMemoryStatusEx, GetSystemPowerStatus, and NetworkInterface.
/// </summary>
public sealed partial class SystemTelemetrySampler
{
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private long _prevRxBytes;
    private long _prevTxBytes;
    private DateTimeOffset _prevNetTime = DateTimeOffset.MinValue;
    private bool _hasCpuBaseline;

    public TelemetrySample Sample(long uptimeSeconds)
    {
        var cpuPct = SampleCpuPercent();
        var ramPct = SampleRamPercent();
        var (rxKbps, txKbps) = SampleNetworkKbps();
        return new TelemetrySample(
            Timestamp: DateTimeOffset.UtcNow.ToString("O"),
            CpuPercent: Math.Round(cpuPct, 1),
            RamPercent: Math.Round(ramPct, 1),
            NetRxKbps: Math.Round(rxKbps, 1),
            NetTxKbps: Math.Round(txKbps, 1),
            UptimeSeconds: uptimeSeconds);
    }

    public static (bool OnAcPower, int BatteryPercent) GetPowerStatus()
    {
        if (!OperatingSystem.IsWindows()) return (true, 100);
        try
        {
            if (GetSystemPowerStatus(out var sps))
            {
                var ac = sps.ACLineStatus == 1;
                var pct = sps.BatteryLifePercent <= 100 ? sps.BatteryLifePercent : 100;
                return (ac, pct);
            }
        }
        catch { }
        return (true, 100);
    }

    private double SampleCpuPercent()
    {
        if (!OperatingSystem.IsWindows()) return 0.0;
        try
        {
            if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0.0;
            var idleTicks = ToUInt64(idle);
            var kernelTicks = ToUInt64(kernel);
            var userTicks = ToUInt64(user);

            if (!_hasCpuBaseline)
            {
                _prevIdle = idleTicks;
                _prevKernel = kernelTicks;
                _prevUser = userTicks;
                _hasCpuBaseline = true;
                return 0.0;
            }

            var dIdle = idleTicks - _prevIdle;
            var dKernel = kernelTicks - _prevKernel;
            var dUser = userTicks - _prevUser;
            _prevIdle = idleTicks;
            _prevKernel = kernelTicks;
            _prevUser = userTicks;

            var total = dKernel + dUser;
            if (total == 0) return 0.0;
            var busy = total > dIdle ? total - dIdle : 0;
            return Math.Clamp((double)busy / total * 100.0, 0.0, 100.0);
        }
        catch
        {
            return 0.0;
        }
    }

    private static double SampleRamPercent()
    {
        if (!OperatingSystem.IsWindows()) return 0.0;
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                return Math.Clamp(mem.dwMemoryLoad, 0u, 100u);
            }
        }
        catch { }
        return 0.0;
    }

    private (double RxKbps, double TxKbps) SampleNetworkKbps()
    {
        try
        {
            long rx = 0;
            long tx = 0;
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }
                var stats = ni.GetIPv4Statistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }

            var now = DateTimeOffset.UtcNow;
            if (_prevNetTime == DateTimeOffset.MinValue)
            {
                _prevRxBytes = rx;
                _prevTxBytes = tx;
                _prevNetTime = now;
                return (0.0, 0.0);
            }

            var elapsedSec = Math.Max(0.25, (now - _prevNetTime).TotalSeconds);
            var rxDelta = Math.Max(0L, rx - _prevRxBytes);
            var txDelta = Math.Max(0L, tx - _prevTxBytes);
            _prevRxBytes = rx;
            _prevTxBytes = tx;
            _prevNetTime = now;

            return ((rxDelta * 8.0) / 1000.0 / elapsedSec, (txDelta * 8.0) / 1000.0 / elapsedSec);
        }
        catch
        {
            return (0.0, 0.0);
        }
    }

    private static ulong ToUInt64(FILETIME ft) =>
        ((ulong)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);
}
