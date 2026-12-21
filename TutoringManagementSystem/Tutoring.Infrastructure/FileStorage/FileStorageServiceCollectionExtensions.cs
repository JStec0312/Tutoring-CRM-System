using Azure;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure.FileStorage.AzureBlobStorage;

namespace Tutoring.Infrastructure.FileStorage;

public static class FileStorageServiceCollectionExtensions
{
    public static IServiceCollection AddFileStorage(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var storageProvider = configuration.GetValue<string>("FileStorage:Provider") ?? "Local";

        if (storageProvider == "Local")
        {
            services.AddOptions<FileStorageOptions>()
                .Bind(configuration.GetSection(FileStorageOptions.SectionName))
                .Validate(
                    FileStorageOptions.IsValid,
                    "FileStorage:RootPath must be configured.")
                .ValidateOnStart();

            services.AddSingleton<IFileStorage, LocalFileStorage>();
        }
        else if (storageProvider == "AzureBlob")
        {
            services.AddOptions<AzureBlobStorageOptions>()
                .Bind(configuration.GetSection(AzureBlobStorageOptions.SectionName))
                .Validate(
                    options => AzureBlobStorageOptions.IsValidContainerUri(options.ContainerUri),
                    "AzureBlobStorage:ContainerUri must be an HTTPS container URL without credentials or a query string.")
                .Validate(
                    options => !string.IsNullOrWhiteSpace(options.SasToken),
                    "AzureBlobStorage:SasToken must be configured.")
                .ValidateOnStart();

            services.AddSingleton<BlobContainerClient>(provider =>
            {
                var options = provider
                    .GetRequiredService<IOptions<AzureBlobStorageOptions>>()
                    .Value;

                return new BlobContainerClient(
                    new Uri(options.ContainerUri),
                    new AzureSasCredential(options.SasToken));
            });

            services.AddSingleton<IFileStorage, AzureBlobFileStorage>();
        }
        else
        {
            throw new InvalidOperationException(
                "FileStorage:Provider must be Local or AzureBlob.");
        }

        return services;
    }
}