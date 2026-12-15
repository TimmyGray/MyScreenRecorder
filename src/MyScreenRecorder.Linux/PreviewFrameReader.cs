using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MyScreenRecorder.Linux;

internal static class PreviewFrameReader
{
    internal static async Task<bool> ReadAsync(Stream stream, byte[] frame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(frame);
        var offset = 0;
        while (offset < frame.Length)
        {
            var read = await stream.ReadAsync(frame.AsMemory(offset, frame.Length - offset), cancellationToken).ConfigureAwait(false);
            if (read == 0) return false;
            offset += read;
        }

        return true;
    }
}
