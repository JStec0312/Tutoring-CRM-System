namespace Tutoring.Api.Features.Students.GetReceivedInvitations;

public sealed record ReceivedInvitationResponse(Guid InvitationId, string Type, string SenderName,
    string? Title, string? Subject, DateTimeOffset CreatedAtUtc, DateTimeOffset ValidUntilUtc);
