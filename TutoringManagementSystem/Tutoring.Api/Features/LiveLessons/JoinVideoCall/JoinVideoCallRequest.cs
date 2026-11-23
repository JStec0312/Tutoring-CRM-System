namespace Tutoring.Api.Features.LiveLessons.JoinVideoCall;

public sealed record JoinVideoCallRequest
{
    public Guid LessonId { get; init; }
}