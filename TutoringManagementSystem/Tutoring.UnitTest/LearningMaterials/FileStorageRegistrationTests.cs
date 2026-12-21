using Azure.Storage.Blobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure.FileStorage;
using Tutoring.Infrastructure.FileStorage.AzureBlobStorage;

namespace Tutoring.UnitTest.LearningMaterials;

public sealed class FileStorageRegistrationTests
{
    [Fact]
    public void Local_ShouldNotRequireAzureConfiguration()
    {
        var services = new ServiceCollection();
        services.AddFileStorage(Configuration(new() { ["FileStorage:RootPath"] = "storage" }));
        using var provider = services.BuildServiceProvider();
        Assert.Equal("storage", provider.GetRequiredService<IOptions<FileStorageOptions>>().Value.RootPath);
        Assert.Null(provider.GetService<BlobContainerClient>());
        Assert.Equal(typeof(LocalFileStorage), Assert.Single(services, x => x.ServiceType == typeof(IFileStorage)).ImplementationType);
    }

    [Fact]
    public void Azure_ShouldResolveStorageWithoutLocalPathAndKeepSasOutOfUri()
    {
        var services = new ServiceCollection();
        services.AddFileStorage(Configuration(new()
        {
            ["FileStorage:Provider"] = "AzureBlob",
            ["AzureBlobStorage:ContainerUri"] = "https://example.blob.core.windows.net/materials",
            ["AzureBlobStorage:SasToken"] = "sv=2025-01-05&sig=test-only"
        }));
        using var provider = services.BuildServiceProvider();
        Assert.IsType<AzureBlobFileStorage>(provider.GetRequiredService<IFileStorage>());
        Assert.Empty(provider.GetRequiredService<BlobContainerClient>().Uri.Query);
    }

    [Fact]
    public void UnknownProvider_ShouldFailRatherThanSilentlyUseLocal()
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddFileStorage(Configuration(new()
        {
            ["FileStorage:Provider"] = "Unknown"
        })));
    }

    [Fact]
    public void Azure_ShouldRejectMissingSas()
    {
        var services = new ServiceCollection();
        services.AddFileStorage(Configuration(new()
        {
            ["FileStorage:Provider"] = "AzureBlob",
            ["AzureBlobStorage:ContainerUri"] = "https://example.blob.core.windows.net/materials"
        }));
        using var provider = services.BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IFileStorage>());
    }

    [Theory]
    [InlineData("http://example.blob.core.windows.net/materials")]
    [InlineData("https://example.blob.core.windows.net/materials?sig=secret")]
    [InlineData("https://example.blob.core.windows.net/materials#fragment")]
    [InlineData("https://example.blob.core.windows.net/")]
    [InlineData("https://example.blob.core.windows.net/materials/file.pdf")]
    [InlineData("")]
    public void Azure_ShouldRejectInvalidContainerUriWithoutExposingItsValue(string uri)
    {
        var services = new ServiceCollection();
        services.AddFileStorage(Configuration(new()
        {
            ["FileStorage:Provider"] = "AzureBlob",
            ["AzureBlobStorage:ContainerUri"] = uri,
            ["AzureBlobStorage:SasToken"] = "test-only"
        }));
        using var provider = services.BuildServiceProvider();
        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IFileStorage>());
        Assert.DoesNotContain("sig=secret", error.ToString());
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
