namespace Tutoring.Api.Features.Parents.GetPendingStudentInvitations;

public sealed record PendingParentInvitationResponse(Guid InvitationId, string Email, DateTimeOffset ValidUntilUtc);
