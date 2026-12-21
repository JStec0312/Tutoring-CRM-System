using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Tutoring.Infrastructure.FileStorage;

public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _rootPath;

    public LocalFileStorage(
        IOptions<FileStorageOptions> options,
        IHostEnvironment environment)
    {
        var configuredPath = options.Value.RootPath;
        // Determining if path is rooted or relative
        // If the configured path is not rooted, combine it with the content root path of the application.
        // This ensures that the root path is always an absolute path.
        _rootPath = Path.IsPathRooted(configuredPath)
            ? Path.GetFullPath(configuredPath)
            : Path.GetFullPath(
                Path.Combine(environment.ContentRootPath, configuredPath));

        Directory.CreateDirectory(_rootPath);
    }

    public async Task<string> SaveAsync(Stream content, string fileExtension, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var extension = FileStorageUtils.NormalizeExtension(fileExtension);
        var storageKey = $"{Guid.NewGuid()}{extension}"; 
        var filePath = FileStorageUtils.GetLocalFullPath(_rootPath, storageKey);
        var created = false;
        try
        {
            await using var fileStream = new FileStream(
                filePath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 81920, useAsync: true);
            created = true;
            await content.CopyToAsync(fileStream, cancellationToken);
            return storageKey;
        }
        catch
        {
            // The destination stream is disposed before cleanup, including on cancellation.
            if (created) File.Delete(filePath);
            throw;
        }
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filePath = FileStorageUtils.GetLocalFullPath(_rootPath, storageKey);
        var fileStream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return Task.FromResult<Stream>(fileStream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filePath = FileStorageUtils.GetLocalFullPath(_rootPath, storageKey);
        File.Delete(filePath);
        return Task.CompletedTask;
    }
}
