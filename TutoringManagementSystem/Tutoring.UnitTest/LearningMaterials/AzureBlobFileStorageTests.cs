using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Tutoring.Infrastructure.FileStorage.AzureBlobStorage;

namespace Tutoring.UnitTest.LearningMaterials;

public sealed class AzureBlobFileStorageTests
{
    [Fact]
    public async Task SaveReadDelete_ShouldPreserveContentAndCallerStreamOwnership()
    {
        var container = new TestContainer();
        var storage = new AzureBlobFileStorage(container);
        using var source = new MemoryStream("%PDF-test"u8.ToArray());
        var key = await storage.SaveAsync(source, " PDF ", default);
        Assert.EndsWith(".pdf", key);
        Assert.True(Guid.TryParse(Path.GetFileNameWithoutExtension(key), out _));
        Assert.False(container.Blob.Overwrite);
        Assert.True(source.CanRead);
        await using (var stream = await storage.OpenReadAsync(key, default))
        {
            using var result = new MemoryStream();
            await stream.CopyToAsync(result);
            Assert.Equal(source.ToArray(), result.ToArray());
        }
        await storage.DeleteAsync(key, default);
        Assert.Equal(DeleteSnapshotsOption.IncludeSnapshots, container.Blob.Snapshots);
        Assert.Null(container.Blob.Data);
        await storage.DeleteAsync(key, default);
        await Assert.ThrowsAsync<FileNotFoundException>(() => storage.OpenReadAsync(key, default));
    }

    [Theory]
    [InlineData("../outside.pdf")]
    [InlineData("..\\outside.pdf")]
    [InlineData("/outside.pdf")]
    [InlineData("")]
    public async Task ReadAndDelete_ShouldRejectInvalidKeysBeforeCallingAzure(string key)
    {
        var container = new TestContainer();
        var storage = new AzureBlobFileStorage(container);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => storage.OpenReadAsync(key, default));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => storage.DeleteAsync(key, default));
        Assert.Equal(0, container.Calls);
    }

    [Theory]
    [InlineData(403, "AuthenticationFailed")]
    [InlineData(404, "ContainerNotFound")]
    [InlineData(500, "InternalError")]
    public async Task AzureErrors_ShouldNotExposeCredentialDetailsOrBeMistakenForMissingFiles(int status, string code)
    {
        var container = new TestContainer();
        container.Blob.Failure = new RequestFailedException(status, "sig=secret-sas-value", code, null);
        var storage = new AzureBlobFileStorage(container);
        using var source = new MemoryStream(new byte[8]);
        var upload = await Assert.ThrowsAsync<IOException>(() => storage.SaveAsync(source, ".pdf", default));
        var read = await Assert.ThrowsAsync<IOException>(() => storage.OpenReadAsync("file.pdf", default));
        var delete = await Assert.ThrowsAsync<IOException>(() => storage.DeleteAsync("file.pdf", default));
        foreach (var error in new[] { upload, read, delete })
        {
            Assert.DoesNotContain("secret-sas-value", error.ToString());
            Assert.Contains(status.ToString(), error.Message);
            Assert.Null(error.InnerException);
        }
    }

    [Fact]
    public async Task AlreadyCancelled_ShouldNotCallAzure()
    {
        var container = new TestContainer();
        var storage = new AzureBlobFileStorage(container);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var source = new MemoryStream(new byte[8]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.SaveAsync(source, ".pdf", cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.OpenReadAsync("file.pdf", cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.DeleteAsync("file.pdf", cancellation.Token));
        Assert.Equal(0, container.Calls);
    }

    [Fact]
    public async Task Save_ShouldAwaitAzureCompletionAndPassCancellation()
    {
        var container = new TestContainer();
        container.Blob.UploadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var storage = new AzureBlobFileStorage(container);
        using var source = new MemoryStream(new byte[8]);
        using var cancellation = new CancellationTokenSource();
        var save = storage.SaveAsync(source, ".png", cancellation.Token);
        Assert.False(save.IsCompleted);
        Assert.Equal(cancellation.Token, container.Blob.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        Assert.Null(container.Blob.Data);
    }

    private sealed class TestContainer : BlobContainerClient
    {
        public TestBlob Blob { get; } = new();
        public int Calls { get; private set; }
        public override BlobClient GetBlobClient(string blobName)
        {
            Calls++;
            return Blob;
        }
    }

    private sealed class TestBlob : BlobClient
    {
        public byte[]? Data { get; private set; }
        public bool Overwrite { get; private set; }
        public DeleteSnapshotsOption Snapshots { get; private set; }
        public CancellationToken Token { get; private set; }
        public RequestFailedException? Failure { get; set; }
        public TaskCompletionSource? UploadGate { get; set; }

        public override async Task<Response<BlobContentInfo>> UploadAsync(
            Stream content, bool overwrite = false, CancellationToken cancellationToken = default)
        {
            Token = cancellationToken;
            if (Failure is not null) throw Failure;
            if (UploadGate is not null) await UploadGate.Task.WaitAsync(cancellationToken);
            Overwrite = overwrite;
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            Data = buffer.ToArray();
            return null!;
        }

        public override Task<Response<BlobDownloadStreamingResult>> DownloadStreamingAsync(
            BlobDownloadOptions options = default!, CancellationToken cancellationToken = default)
        {
            Token = cancellationToken;
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null) throw Failure;
            if (Data is null) throw new RequestFailedException(404, "Missing", "BlobNotFound", null);
            var result = BlobsModelFactory.BlobDownloadStreamingResult(content: new MemoryStream(Data));
            return Task.FromResult(Response.FromValue(result, null!));
        }

        public override Task<Response> DeleteAsync(
            DeleteSnapshotsOption snapshotsOption = DeleteSnapshotsOption.None,
            BlobRequestConditions conditions = default!, CancellationToken cancellationToken = default)
        {
            Token = cancellationToken;
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null) throw Failure;
            if (Data is null) throw new RequestFailedException(404, "Missing", "BlobNotFound", null);
            Snapshots = snapshotsOption;
            Data = null;
            return Task.FromResult<Response>(null!);
        }
    }
}
