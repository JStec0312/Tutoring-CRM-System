namespace Tutoring.Api.Features.LiveLessons.JoinVideoCall;

public sealed record JoinVideoCallResponse(
    string ServerUrl,
    string RoomName,
    string AccessToken,
    DateTimeOffset ExpiresAtUtc
);