namespace Tutoring.Infrastructure.FileStorage;

public static class FileStorageUtils
{
    public static string NormalizeExtension(string fileExtension)
    {
        if (string.IsNullOrWhiteSpace(fileExtension))
        {
            return string.Empty;
        }

        var extension = fileExtension.Trim();
        if (!extension.StartsWith('.'))
        {
            extension = $".{extension}";
        }

        if (extension.Skip(1).Any(character => !char.IsAsciiLetterOrDigit(character)))
        {
            throw new ArgumentException("Invalid file extension.", nameof(fileExtension));
        }

        return extension.ToLowerInvariant();
    }

    public static void ValidateStorageKey(string storageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        if (storageKey.Contains('/') || storageKey.Contains('\\') || Path.IsPathRooted(storageKey))
        {
            throw new ArgumentException("Invalid storage key.", nameof(storageKey));
        }
    }

    public static string GetLocalFullPath(string rootPath, string storageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ValidateStorageKey(storageKey);

        var resolvedRootPath = Path.GetFullPath(rootPath);
        var fullPath = Path.GetFullPath(Path.Combine(resolvedRootPath, storageKey));
        var rootPathWithSeparator = resolvedRootPath.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        var comparison = StringComparison.Ordinal;
        if (OperatingSystem.IsWindows())
        {
            comparison = StringComparison.OrdinalIgnoreCase;
        }

        if (!fullPath.StartsWith(rootPathWithSeparator, comparison))
        {
            throw new ArgumentException("Storage key resolves outside the storage root.", nameof(storageKey));
        }

        return fullPath;
    }
}
