using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MyScreenRecorder.Platform.Linux;

/// <summary>Owns Linux x64 procfs descriptors and pipe handles. An unreadable identity cannot authorize a write or prove exit.</summary>
internal static class LinuxProcessProbe
{
    private const int OPath = 0x200000;
    private const int OCloexec = 0x80000;
    private const int ONonblock = 0x800;
    private const int OWronly = 1;
    private const int ODirectory = 0x10000;
    private const uint FileTypeMask = 0xf000;
    private const uint Fifo = 0x1000;

    [StructLayout(LayoutKind.Explicit, Size = 120)]
    private struct StatFs { [FieldOffset(0)] internal long Type; }

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    internal struct Stat
    {
        [FieldOffset(0)] internal ulong Device;
        [FieldOffset(8)] internal ulong Inode;
        [FieldOffset(24)] internal uint Mode;
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open(string path, int flags);
    [DllImport("libc", EntryPoint = "openat", SetLastError = true)]
    private static extern int OpenAt(int directory, string path, int flags);
    [DllImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static extern long SyscallFstat(long number, long fd, out Stat stat);
    [DllImport("libc", EntryPoint = "fstatfs", SetLastError = true)]
    private static extern int Fstatfs(int fd, out StatFs stat);
    [DllImport("libc", EntryPoint = "sysconf", SetLastError = true)]
    private static extern long Sysconf(int name);
    [DllImport("libc", EntryPoint = "readlink", SetLastError = true)]
    private static extern long Readlink(string path, byte[] buffer, nuint count);
    [DllImport("libc", EntryPoint = "write", SetLastError = true)]
    private static extern long Write(int fd, byte[] buffer, nuint count);

    private static long Fstat(int fd, out Stat stat)
    {
        // The glibc fstat export needs 2.33. Linux x86-64 uses syscall 5 with this struct stat layout.
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64) { stat = default; return -1; }
        return SyscallFstat(5, fd, out stat);
    }

    internal static int ArgumentLimit()
    {
        var value = Sysconf(0); // _SC_ARG_MAX from glibc's bits/confname.h
        return value is > 0 and < int.MaxValue ? (int)value : 0;
    }

    internal static bool IsProcfs(SafeFileHandle directory)
    {
        return RuntimeInformation.ProcessArchitecture == Architecture.X64 && Fstatfs(directory.DangerousGetHandle().ToInt32(), out var result) == 0 && result.Type == 0x9fa0;
    }

    internal static SafeFileHandle? OpenDirectory(string path)
    {
        var fd = Open(path, ODirectory | OCloexec);
        return fd < 0 ? null : new SafeFileHandle((IntPtr)fd, true);
    }

    internal static SafeFileHandle? OpenDirectory(SafeFileHandle directory, string name, out int error)
    {
        var fd = OpenAt(directory.DangerousGetHandle().ToInt32(), name, ODirectory | OCloexec);
        error = fd < 0 ? Marshal.GetLastPInvokeError() : 0;
        return fd < 0 ? null : new SafeFileHandle((IntPtr)fd, true);
    }

    internal static byte[]? Read(SafeFileHandle directory, string name, int maximum)
    {
        return Read(directory, name, maximum, out _);
    }

    internal static byte[]? Read(SafeFileHandle directory, string name, int maximum, out int error)
    {
        var fd = OpenAt(directory.DangerousGetHandle().ToInt32(), name, OCloexec);
        error = fd < 0 ? Marshal.GetLastPInvokeError() : 0;
        if (fd < 0) return null;
        using var handle = new SafeFileHandle((IntPtr)fd, true);
        using var result = new MemoryStream();
        var buffer = new byte[4096];
        try
        {
            using var stream = new FileStream(handle, FileAccess.Read);
            int count;
            while ((count = stream.Read(buffer, 0, Math.Min(buffer.Length, maximum + 1 - (int)result.Length))) > 0)
            {
                result.Write(buffer, 0, count);
                if (result.Length > maximum) { error = 75; return null; }
            }
            return result.ToArray();
        }
        catch (IOException) { error = 5; return null; }
    }

    internal static bool IdentityAt(SafeFileHandle directory, string name, out Stat identity)
    {
        var fd = OpenAt(directory.DangerousGetHandle().ToInt32(), name, OPath | OCloexec);
        if (fd < 0) { identity = default; return false; }
        using var handle = new SafeFileHandle((IntPtr)fd, true);
        return Fstat(fd, out identity) == 0;
    }

    internal static bool IdentityPath(string path, out Stat identity)
    {
        var fd = Open(path, OPath | OCloexec);
        if (fd < 0) { identity = default; return false; }
        using var handle = new SafeFileHandle((IntPtr)fd, true);
        return Fstat(fd, out identity) == 0;
    }

    internal static bool Identity(SafeFileHandle handle, out Stat identity) => Fstat(handle.DangerousGetHandle().ToInt32(), out identity) == 0;

    internal static bool Same(Stat left, Stat right) => left.Device == right.Device && left.Inode == right.Inode;

    internal static PinnedPipe? PinPipe(string path)
    {
        var raw = Open(path, OPath | OCloexec);
        return PinOpenedPipe(raw);
    }

    internal static PinnedPipe? PinPipe(int processDirectory)
    {
        return PinOpenedPipe(OpenAt(processDirectory, "fd/0", OPath | OCloexec));
    }

    private static PinnedPipe? PinOpenedPipe(int raw)
    {
        if (raw < 0) return null;
        var pin = new SafeFileHandle((IntPtr)raw, true);
        try
        {
            var pinnedPath = "/proc/self/fd/" + raw;
            var link = new byte[128];
            var length = Readlink(pinnedPath, link, (nuint)link.Length);
            if (length <= 7 || length >= link.Length || !System.Text.Encoding.ASCII.GetString(link, 0, (int)length).StartsWith("pipe:[", StringComparison.Ordinal)) return null;
            if (Fstat(raw, out var identity) != 0 || (identity.Mode & FileTypeMask) != Fifo) return null;
            var result = new PinnedPipe(pin, identity);
            pin = null!;
            return result;
        }
        finally { pin?.Dispose(); }
    }

    internal sealed class PinnedPipe : IDisposable
    {
        private readonly SafeFileHandle _pin;
        internal Stat Identity { get; }
        internal PinnedPipe(SafeFileHandle pin, Stat identity) { _pin = pin; Identity = identity; }
        internal PipeWriter? OpenWriter()
        {
            var raw = Open("/proc/self/fd/" + _pin.DangerousGetHandle().ToInt32(), OWronly | ONonblock | OCloexec);
            if (raw < 0) return null;
            var handle = new SafeFileHandle((IntPtr)raw, true);
            if (Fstat(raw, out var actual) != 0 || !Same(actual, Identity) || (actual.Mode & FileTypeMask) != Fifo)
            {
                handle.Dispose();
                return null;
            }
            return new PipeWriter(handle);
        }
        internal bool Matches(SafeFileHandle processDirectory)
        {
            // Both ends of a pipe share the inode. Only the read end can be the recorder's stdin.
            var info = Read(processDirectory, "fdinfo/0", 4096);
            return info is not null && IsReadEnd(info) && IdentityAt(processDirectory, "fd/0", out var current)
                && Same(Identity, current) && (current.Mode & FileTypeMask) == Fifo;
        }

        private static bool IsReadEnd(byte[] info)
        {
            if (info.Length == 0 || info[^1] != (byte)'\n') return false;
            var found = false;
            foreach (var line in System.Text.Encoding.ASCII.GetString(info).Split('\n'))
            {
                if (!line.StartsWith("flags:", StringComparison.Ordinal)) continue;
                var octal = line.AsSpan(6).Trim();
                if (found || octal.IsEmpty) return false;
                found = true;
                var flags = 0;
                foreach (var digit in octal)
                {
                    if (digit is < '0' or > '7' || flags > (int.MaxValue >> 3)) return false;
                    flags = (flags << 3) | (digit - '0');
                }
                if ((flags & (OPath | 3)) != 0) return false;
            }
            return found;
        }

        public void Dispose() => _pin.Dispose();
    }

    internal sealed class PipeWriter : IDisposable
    {
        private readonly SafeFileHandle _handle;
        internal PipeWriter(SafeFileHandle handle) { _handle = handle; }
        internal bool WriteQuit() => Write(_handle.DangerousGetHandle().ToInt32(), [(byte)'q', (byte)'\n'], 2) == 2;
        public void Dispose() => _handle.Dispose();
    }
}
