namespace Tutoring.Infrastructure.Messaging.Contracts;
public sealed record ParentInvitationCreatedIntegrationEvent(
    Guid InvitationId, string Email, string InvitationToken, string ParentName, DateTimeOffset ValidUntilUtc)
{
    public const string EventType = "parent-invitations.created.v1";
}
