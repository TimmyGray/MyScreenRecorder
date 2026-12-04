using System.Linq;
using System.Reflection;
using Xunit;

namespace MyScreenRecorder.Platform.Linux.Tests;

public sealed class IntegrationCollectionTests
{
    [Fact]
    public void Real_time_integration_classes_share_a_nonparallel_collection()
    {
        Assert.True(typeof(IntegrationCollection).GetCustomAttribute<CollectionDefinitionAttribute>()!.DisableParallelization);
        var integrationClasses = typeof(IntegrationCollectionTests).Assembly.GetTypes()
            .Where(type => type.GetCustomAttributes(false).OfType<TraitAttribute>().Any(trait => trait.Name == "Category" && trait.Value == "Integration"))
            .OrderBy(type => type.Name)
            .ToArray();
        Assert.NotEmpty(integrationClasses);
        Assert.All(integrationClasses, type => Assert.Equal(typeof(IntegrationCollection), type.GetCustomAttribute<CollectionAttribute>()!.Type));
    }
}
