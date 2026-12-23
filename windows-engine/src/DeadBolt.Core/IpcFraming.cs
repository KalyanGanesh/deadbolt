using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using DeadBolt.Contracts;

namespace DeadBolt.Core;

/// <summary>
/// Length-prefixed UTF-8 JSON framing over ACL-hardened Windows Named Pipes.
/// Each frame: 4-byte little-endian uint32 length + UTF-8 JSON payload (max 1 MiB).
/// </summary>
public static class IpcFraming
{
    public static async Task WriteFrameAsync(Stream stream, string json, CancellationToken ct)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        if (payload.Length > DeadBoltConstants.MaxIpcFrameBytes)
        {
            throw new InvalidOperationException($"IPC frame size {payload.Length} exceeds limit {DeadBoltConstants.MaxIpcFrameBytes}.");
        }

        var header = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)payload.Length);
        await stream.WriteAsync(header, ct).ConfigureAwait(false);
        await stream.WriteAsync(payload, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<string?> ReadFrameAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[4];
        var read = await ReadExactAsync(stream, header, ct).ConfigureAwait(false);
        if (read == 0)
        {
            return null; // Clean disconnect
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length == 0 || length > DeadBoltConstants.MaxIpcFrameBytes)
        {
            throw new InvalidDataException($"Invalid IPC frame length: {length}.");
        }

        var buffer = new byte[length];
        var bodyRead = await ReadExactAsync(stream, buffer, ct).ConfigureAwait(false);
        if (bodyRead != length)
        {
            throw new EndOfStreamException($"Truncated IPC frame: expected {length} bytes, got {bodyRead}.");
        }

        return Encoding.UTF8.GetString(buffer);
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (n == 0)
            {
                return total == 0 ? 0 : throw new EndOfStreamException("Unexpected end of IPC stream.");
            }
            total += n;
        }
        return total;
    }

    /// <summary>
    /// Builds a strict local-only ACL allowing SYSTEM, Administrators, and local Interactive
    /// desktop users (so non-elevated Start Menu DeadBolt.Panel can talk to LocalSystem service).
    /// Explicitly denies network/anonymous access.
    /// </summary>
    public static PipeSecurity CreateHardenedPipeSecurity(SecurityIdentifier? interactiveUserSid = null)
    {
        var security = new PipeSecurity();

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var interactiveSid = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);
        var networkSid = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);
        var anonymousSid = new SecurityIdentifier(WellKnownSidType.AnonymousSid, null);

        security.AddAccessRule(new PipeAccessRule(systemSid, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(adminsSid, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(interactiveSid, PipeAccessRights.ReadWrite, AccessControlType.Allow));

        var userSid = interactiveUserSid ?? WindowsIdentity.GetCurrent().User;
        if (userSid is not null && !userSid.Equals(systemSid) && !userSid.Equals(adminsSid))
        {
            security.AddAccessRule(new PipeAccessRule(userSid, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        }

        security.AddAccessRule(new PipeAccessRule(networkSid, PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(anonymousSid, PipeAccessRights.FullControl, AccessControlType.Deny));

        return security;
    }

    public static NamedPipeServerStream CreateServerPipe(string pipeName, int maxInstances = 4, SecurityIdentifier? userSid = null)
    {
        var security = CreateHardenedPipeSecurity(userSid);
        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.InOut,
            maxInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 64 * 1024,
            outBufferSize: 64 * 1024,
            security);
    }
}
