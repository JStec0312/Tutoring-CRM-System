namespace Tutoring.Infrastructure.Authentication.ParentalConsent;

public sealed class ParentalConsentOptions
{
    public const string SectionName = "ParentalConsent";
    public string ConfirmationUrl { get; init; } = "http://localhost:8081/parental-consent";
}
