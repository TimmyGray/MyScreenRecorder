using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

[Collection(typeof(ProcessEnvironmentCollection))]
public sealed class UnixSocketPipeFactoryTests : IDisposable
{
    private const string SessionId = "0123456789abcdef0123456789abcdef";
    private readonly DirectoryInfo _root;

    public UnixSocketPipeFactoryTests()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the Unix socket factory needs Unix domain sockets");
        _root = Directory.CreateTempSubdirectory("msr-socket-tests-");
    }

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public async Task Rooted_runtime_directory_connects_carries_bytes_and_unlinks_on_dispose()
    {
        var factory = new UnixSocketPipeFactory(_root.FullName);
        var pipe = factory.Create(SessionId, 7);
        var path = Path.Combine(_root.FullName, "srec_" + SessionId + "_7");
        using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        client.ReceiveTimeout = 5000;
        try
        {
            Assert.Equal("unix:" + path, pipe.FfmpegInput);
            Assert.True(File.Exists(path));
            client.Connect(new UnixDomainSocketEndPoint(path));
            await pipe.WaitForConnectionAsync(TestContext.Current.CancellationToken);
            await pipe.Stream.WriteAsync(new byte[] { 1, 2, 3, 4 }, TestContext.Current.CancellationToken);
            var received = new byte[4];
            Assert.Equal(4, client.Receive(received));
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, received);
        }
        finally
        {
            pipe.Dispose();
        }

        pipe.Dispose();
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("missing")]
    [InlineData("relative")]
    public void Unusable_runtime_directory_uses_the_CoreFx_fallback(string? kind)
    {
        string? runtime = kind switch
        {
            "missing" => Path.Combine(_root.FullName, "does-not-exist"),
            "relative" => RelativeExistingDirectory(),
            _ => kind,
        };
        var factory = new UnixSocketPipeFactory(runtime);
        var leaf = "srec_" + SessionId + "_0";
        var expected = UnixSocketPipeFactory.SocketFilePath(leaf);
        var pipe = factory.Create(SessionId, 0);
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(Path.IsPathRooted(expected));
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }

        Assert.False(File.Exists(expected));
    }

    [Theory]
    [InlineData(107, true)]
    [InlineData(108, false)]
    public void Rooted_socket_path_limit_is_107_utf8_bytes(int bytes, bool rooted)
    {
        var directory = DirectoryForByteLength(bytes, SessionId, 0);
        var rootedPath = Path.Combine(directory, "srec_" + SessionId + "_0");
        Assert.Equal(bytes, Encoding.UTF8.GetByteCount(rootedPath));
        var expected = rooted ? rootedPath : UnixSocketPipeFactory.SocketFilePath("srec_" + SessionId + "_0");
        var pipe = new UnixSocketPipeFactory(directory).Create(SessionId, 0);
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    [Fact]
    public void Utf8_bytes_not_character_count_decide_the_limit()
    {
        var directory = DirectoryForUnicodeLength(107, 108);
        var rootedPath = Path.Combine(directory, "srec_" + SessionId + "_0");
        Assert.Equal(107, rootedPath.Length);
        Assert.Equal(108, Encoding.UTF8.GetByteCount(rootedPath));
        var expected = UnixSocketPipeFactory.SocketFilePath("srec_" + SessionId + "_0");
        var pipe = new UnixSocketPipeFactory(directory).Create(SessionId, 0);
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    [Fact]
    public void Default_factory_reads_XDG_RUNTIME_DIR()
    {
        using var scope = new EnvironmentScope(("XDG_RUNTIME_DIR", _root.FullName));
        var factory = new UnixSocketPipeFactory();
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", Path.Combine(_root.FullName, "changed-after-construction"));
        var pipe = factory.Create(SessionId, 0);
        var expected = Path.Combine(_root.FullName, "srec_" + SessionId + "_0");
        try
        {
            Assert.Equal("unix:" + expected, pipe.FfmpegInput);
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    [Fact]
    public void A_disposed_socket_name_can_be_reused()
    {
        var factory = new UnixSocketPipeFactory(_root.FullName);
        factory.Create(SessionId, 0).Dispose();
        var pipe = factory.Create(SessionId, 0);
        var expected = Path.Combine(_root.FullName, "srec_" + SessionId + "_0");
        try
        {
            Assert.True(File.Exists(expected));
        }
        finally
        {
            pipe.Dispose();
        }
    }

    private string RelativeExistingDirectory()
    {
        var directory = Path.Combine(_root.FullName, "relative-runtime");
        Directory.CreateDirectory(directory);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, directory);
        Assert.False(Path.IsPathRooted(relative));
        return relative;
    }

    private string DirectoryForByteLength(int targetBytes, string sessionId, int index)
    {
        var leaf = $"srec_{sessionId}_{index}";
        var padding = targetBytes - Encoding.UTF8.GetByteCount(_root.FullName) - 2 - Encoding.UTF8.GetByteCount(leaf);
        Assert.True(padding > 0);
        var directory = Path.Combine(_root.FullName, new string('a', padding));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private string DirectoryForUnicodeLength(int targetCharacters, int targetBytes)
    {
        var leaf = "srec_" + SessionId + "_0";
        var paddingCharacters = targetCharacters - _root.FullName.Length - 2 - leaf.Length;
        var paddingBytes = targetBytes - Encoding.UTF8.GetByteCount(_root.FullName) - 2 - Encoding.UTF8.GetByteCount(leaf);
        Assert.Equal(paddingCharacters + 1, paddingBytes);
        var directory = Path.Combine(_root.FullName, "é" + new string('a', paddingCharacters - 1));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
