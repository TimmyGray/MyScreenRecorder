using System.IO;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace MyScreenRecorder.Platform.Linux;

[SupportedOSPlatform("linux")]
internal sealed class UnixSocketPipe : IAudioPipe
{
    private readonly NamedPipeServerStream _pipe;

    public UnixSocketPipe(string filePath, NamedPipeServerStream pipe)
    {
        FfmpegInput = "unix:" + filePath;
        _pipe = pipe;
    }

    public string FfmpegInput { get; }

    public Stream Stream => _pipe;

    public Task WaitForConnectionAsync(CancellationToken cancellationToken) => _pipe.WaitForConnectionAsync(cancellationToken);

    public void Dispose()
    {
        _pipe.Dispose();
    }
}
