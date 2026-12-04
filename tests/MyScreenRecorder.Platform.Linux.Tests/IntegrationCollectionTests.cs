using System.Reflection;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class IntegrationCollectionTests
{
    [Fact]
    public void Real_time_integration_classes_share_a_nonparallel_collection()
    {
        Assert.True(typeof(IntegrationCollection).GetCustomAttribute<CollectionDefinitionAttribute>()!.DisableParallelization);
        var integrationClasses = new[] { typeof(LinuxAppProcessTests), typeof(LauncherHostProcessTests), typeof(FfmpegSegmentIntegrationTests) };
        Assert.All(integrationClasses, type => Assert.Equal(typeof(IntegrationCollection), type.GetCustomAttribute<CollectionAttribute>()!.Type));
    }
}
