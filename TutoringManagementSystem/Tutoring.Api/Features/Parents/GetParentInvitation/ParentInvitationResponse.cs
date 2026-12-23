namespace Tutoring.Api.Features.Parents.GetParentInvitation;

public sealed record ParentInvitationResponse(string ParentName, DateTimeOffset ValidUntilUtc);
