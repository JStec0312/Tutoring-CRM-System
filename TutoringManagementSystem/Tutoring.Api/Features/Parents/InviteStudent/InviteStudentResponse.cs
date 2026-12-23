namespace Tutoring.Api.Features.Parents.InviteStudent;

public sealed record InviteStudentResponse(Guid InvitationId, string InvitationUrl, DateTimeOffset ValidUntilUtc);
