using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Tutoring.Infrastructure.FileStorage.AzureBlobStorage;

public sealed class AzureBlobFileStorage(BlobContainerClient containerClient) : IFileStorage
{
    public async Task<string> SaveAsync(
        Stream content, string fileExtension, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        cancellationToken.ThrowIfCancellationRequested();

        var extension = FileStorageUtils.NormalizeExtension(fileExtension);
        var storageKey = $"{Guid.NewGuid()}{extension}";
        var blobClient = containerClient.GetBlobClient(storageKey);

        try
        {
            await blobClient.UploadAsync(content, overwrite: false, cancellationToken: cancellationToken);
            return storageKey;
        }
        catch (RequestFailedException exception)
        {
            throw StorageFailure("upload", exception);
        }
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        FileStorageUtils.ValidateStorageKey(storageKey);
        cancellationToken.ThrowIfCancellationRequested();
        var blobClient = containerClient.GetBlobClient(storageKey);

        try
        {
            var response = await blobClient.DownloadStreamingAsync(cancellationToken: cancellationToken);
            // Ownership transfers to the caller, which must dispose the stream.
            return response.Value.Content;
        }
        catch (RequestFailedException exception)
            when (exception.Status == 404 && exception.ErrorCode == BlobErrorCode.BlobNotFound.ToString())
        {
            throw new FileNotFoundException("The material file was not found.");
        }
        catch (RequestFailedException exception)
        {
            throw StorageFailure("download", exception);
        }
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        FileStorageUtils.ValidateStorageKey(storageKey);
        cancellationToken.ThrowIfCancellationRequested();
        var blobClient = containerClient.GetBlobClient(storageKey);

        try
        {
            await blobClient.DeleteAsync(
                snapshotsOption: DeleteSnapshotsOption.IncludeSnapshots,
                cancellationToken: cancellationToken);
        }
        catch (RequestFailedException exception)
            when (exception.Status == 404 && exception.ErrorCode == BlobErrorCode.BlobNotFound.ToString())
        {
            // Repeated cleanup succeeds when the file is already absent.
        }
        catch (RequestFailedException exception)
        {
            throw StorageFailure("deletion", exception);
        }
    }

    private static IOException StorageFailure(string operation, RequestFailedException exception)
    {
        // Do not propagate SDK response bodies or credential-bearing URLs into API errors or logs.
        return new IOException($"Azure Blob Storage {operation} failed. HTTP status: {exception.Status}.");
    }
}
