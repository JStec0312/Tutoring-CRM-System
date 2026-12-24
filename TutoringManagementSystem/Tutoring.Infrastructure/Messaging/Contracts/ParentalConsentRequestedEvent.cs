namespace Tutoring.Infrastructure.Messaging.Contracts;

public sealed record ParentalConsentRequestedEvent(string ParentEmail, string StudentEmail, string Token)
{
    public const string EventType = "parental-consent.requested";
}
