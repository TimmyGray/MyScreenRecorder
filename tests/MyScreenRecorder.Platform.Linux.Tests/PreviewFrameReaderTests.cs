using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class PreviewFrameReaderTests
{
    [Fact]
    public async Task Complete_frames_are_assembled_across_short_reads()
    {
        var stream = new ChunkedStream(new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, 2);
        var first = new byte[6];
        var second = new byte[6];

        Assert.True(await PreviewFrameReader.ReadAsync(stream, first, TestContext.Current.CancellationToken));
        Assert.True(await PreviewFrameReader.ReadAsync(stream, second, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5 }, first);
        Assert.Equal(new byte[] { 6, 7, 8, 9, 10, 11 }, second);
    }

    [Fact]
    public async Task Clean_eof_before_a_frame_returns_false()
    {
        var stream = new ChunkedStream(Array.Empty<byte>(), 2);
        var frame = new byte[4];

        Assert.False(await PreviewFrameReader.ReadAsync(stream, frame, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Partial_final_frame_returns_false_without_padding_the_remainder()
    {
        var stream = new ChunkedStream(new byte[] { 1, 2, 3 }, 2);
        var frame = new byte[] { 9, 9, 9, 9 };

        Assert.False(await PreviewFrameReader.ReadAsync(stream, frame, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 1, 2, 3, 9 }, frame);
    }

    private sealed class ChunkedStream : Stream
    {
        private readonly byte[] _bytes;
        private readonly int _chunk;
        private int _position;

        internal ChunkedStream(byte[] bytes, int chunk)
        {
            _bytes = bytes;
            _chunk = chunk;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            var count = Math.Min(Math.Min(buffer.Length, _chunk), _bytes.Length - _position);
            _bytes.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(Read(buffer.Span));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
