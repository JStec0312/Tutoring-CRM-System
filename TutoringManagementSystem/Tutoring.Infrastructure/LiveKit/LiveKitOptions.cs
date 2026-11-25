namespace Tutoring.Infrastructure.LiveKit;
public sealed class LiveKitOptions
{
    public const string SectionName = "LiveKit";

    public string ApiKey { get; set; } = "";
    public string ApiSecret { get; set; } = "";
    public string PublicUrl { get; set; } = "http://localhost:7880";

    public string InternalUrl { get; set; } = "";

    public int TokenLifetimeMinutes { get; set; } = 5;
}