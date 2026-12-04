using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;

namespace MyScreenRecorder.Platform.Linux;

/// <summary>
/// Creates the listening Unix-domain-socket endpoint for one segment. The socket is rooted under
/// <c>XDG_RUNTIME_DIR</c> when that directory is usable and its UTF-8 path fits in 107 bytes; otherwise it uses
/// the .NET <c>CoreFxPipe_</c> fallback under the temp directory. Creation throws the underlying path/socket
/// exception. Disposing the returned pipe closes it and unlinks the socket file.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class UnixSocketPipeFactory : IAudioPipeFactory
{
    private const int MaxRootedPathBytes = 107;
    private readonly string? _runtimeDirectory;

    public UnixSocketPipeFactory()
        : this(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"))
    {
    }

    internal UnixSocketPipeFactory(string? runtimeDirectory)
    {
        _runtimeDirectory = runtimeDirectory;
    }

    public IAudioPipe Create(string sessionId, int index)
    {
        var name = SocketPath(_runtimeDirectory, sessionId, index);
        var filePath = SocketFilePath(name);
        return new UnixSocketPipe(filePath, new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 0, 1 << 20));
    }

    internal static string SocketPath(string? runtimeDirectory, string sessionId, int index)
    {
        var leaf = $"srec_{sessionId}_{index}";
        if (!string.IsNullOrEmpty(runtimeDirectory))
        {
            var rooted = Path.Combine(runtimeDirectory, leaf);
            if (Path.IsPathRooted(rooted) && Directory.Exists(runtimeDirectory) && Encoding.UTF8.GetByteCount(rooted) <= MaxRootedPathBytes)
            {
                return rooted;
            }
        }

        return leaf;
    }

    internal static string SocketFilePath(string name)
    {
        return Path.IsPathRooted(name)
            ? name
            : Path.GetFullPath(Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + name));
    }
}
