namespace MyScreenRecorder.Linux;

internal static class LinuxAudioStatus
{
    internal static string? Text(string? catalogError, string? captureError)
    {
        if (catalogError is not null) return catalogError;
        return captureError is null ? null : "ERROR: " + captureError;
    }
}
