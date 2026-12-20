namespace Tutoring.Infrastructure.FileStorage;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    public string RootPath { get; set; } = string.Empty;

    public static bool IsValid(FileStorageOptions options)
    {
        return !string.IsNullOrWhiteSpace(options.RootPath);
    }
}
