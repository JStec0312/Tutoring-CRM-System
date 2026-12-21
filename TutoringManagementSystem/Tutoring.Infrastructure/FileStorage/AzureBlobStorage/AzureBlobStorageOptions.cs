namespace Tutoring.Infrastructure.FileStorage.AzureBlobStorage;

public sealed class AzureBlobStorageOptions
{
    public const string SectionName = "AzureBlobStorage";

    public string ContainerUri { get; set; } = string.Empty;

    public string SasToken { get; set; } = string.Empty;

    public static bool IsValidContainerUri(string containerUri)
    {
        if (!Uri.TryCreate(containerUri, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment)
            && string.IsNullOrEmpty(uri.UserInfo)
            && uri.AbsolutePath.Trim('/').Length > 0
            && !uri.AbsolutePath.Trim('/').Contains('/');
    }
}
