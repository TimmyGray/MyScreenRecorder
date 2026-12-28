using System;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace MyScreenRecorder.Platform.Linux;

public sealed class LinuxInstanceLock : IDisposable
{
    private readonly Socket _socket;

    private LinuxInstanceLock(Socket socket) => _socket = socket;

    /// <summary>Atomically acquires the effective user lock in this network namespace; throws on occupancy or socket failure.</summary>
    public static LinuxInstanceLock Acquire()
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
        try
        {
            try { socket.Bind(new UnixDomainSocketEndPoint("\0MyScreenRecorder." + GetEffectiveUserId().ToString(CultureInfo.InvariantCulture))); }
            catch (SocketException error) when (error.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                throw new LinuxInstanceOccupiedException(error);
            }
            return new LinuxInstanceLock(socket);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public void Dispose() => _socket.Dispose();

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();
}

public sealed class LinuxInstanceOccupiedException : Exception
{
    internal LinuxInstanceOccupiedException(Exception cause) : base("Instance lock is already in use.", cause) { }
}
