using System.Runtime.InteropServices;

namespace DeadBolt.Service;

/// <summary>
/// Applies a hardened Win32 Service DACL to DeadBoltService via SetServiceObjectSecurity
/// so standard users (and accidental stops) cannot stop, pause, or delete the service.
/// SYSTEM retains full control; Administrators retain query/read access (Safe Mode/recovery intact).
/// Safely returns false when running outside an elevated SCM context (e.g. dev / CI).
/// </summary>
internal static partial class ServiceDaclHelper
{
    private const uint SC_MANAGER_CONNECT = 0x0001;
    private const uint WRITE_DAC = 0x00040000;
    private const uint READ_CONTROL = 0x00020000;
    private const uint DACL_SECURITY_INFORMATION = 0x00000004;

    // SDDL:
    //   SY = LocalSystem (full control: GA)
    //   BA = Built-in Administrators (query/read/start/interrogate, no STOP/DELETE)
    //   IU = Interactive Users (query status only)
    public const string HardenedServiceSddl =
        "D:(A;;GA;;;SY)(A;;CCLCSWLOCRRC;;;BA)(A;;CCLCSWLOCRRC;;;IU)";

    public static (bool Applied, string Reason) TryApplyTamperDacl(string serviceName)
    {
        if (!OperatingSystem.IsWindows()) return (false, "non_windows");

        nint scm = nint.Zero;
        nint svc = nint.Zero;
        nint secDesc = nint.Zero;
        try
        {
            scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
            if (scm == nint.Zero) return (false, $"OpenSCManager failed ({Marshal.GetLastWin32Error()})");

            svc = OpenServiceW(scm, serviceName, READ_CONTROL | WRITE_DAC);
            if (svc == nint.Zero) return (false, $"OpenService failed ({Marshal.GetLastWin32Error()})");

            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(
                    HardenedServiceSddl, 1 /* SDDL_REVISION_1 */, out secDesc, out _))
            {
                return (false, $"SDDL parse failed ({Marshal.GetLastWin32Error()})");
            }

            if (!SetServiceObjectSecurity(svc, DACL_SECURITY_INFORMATION, secDesc))
            {
                return (false, $"SetServiceObjectSecurity failed ({Marshal.GetLastWin32Error()})");
            }

            return (true, "dacl_hardened");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            if (secDesc != nint.Zero) LocalFree(secDesc);
            if (svc != nint.Zero) CloseServiceHandle(svc);
            if (scm != nint.Zero) CloseServiceHandle(scm);
        }
    }

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenSCManagerW(string? lpMachineName, string? lpDatabaseName, uint dwDesiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenServiceW(nint hSCManager, string lpServiceName, uint dwDesiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(nint hSCObject);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string stringSecurityDescriptor,
        uint stringSDRevision,
        out nint securityDescriptor,
        out uint securityDescriptorSize);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetServiceObjectSecurity(
        nint hService,
        uint dwSecurityInformation,
        nint lpSecurityDescriptor);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint hMem);
}
