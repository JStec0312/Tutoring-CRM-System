namespace Tutoring.Api.Features.LiveLessons.WhiteBoard.JoinLessonWhiteboard;

public sealed record JoinLessonWhiteboardResponse(
    Guid LessonId,
    bool CanEdit);