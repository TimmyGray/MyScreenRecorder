using System;
using MyScreenRecorder.Linux;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class LinuxCrashHandlerTests
{
    [Fact]
    public void Null_exception_object_uses_the_WPF_fallback_text()
    {
        Assert.Equal("Unknown error", LinuxCrashHandler.Text(null));
    }

    [Fact]
    public void Exception_uses_its_full_ToString_text()
    {
        var error = new InvalidOperationException("crash probe");

        Assert.Equal(error.ToString(), LinuxCrashHandler.Text(error));
        Assert.Contains("crash probe", LinuxCrashHandler.Text(error));
    }

    [Fact]
    public void Non_exception_object_uses_its_ToString_text()
    {
        Assert.Equal("opaque failure", LinuxCrashHandler.Text("opaque failure"));
    }
}
