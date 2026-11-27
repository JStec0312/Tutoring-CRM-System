namespace Tutoring.Api.Features.LiveLessons.GetLessonWhiteboard;

public sealed record GetLessonWhiteboardResponse(
    Guid LessonId,
    string SceneJson,
    long Version,
    bool CanEdit,
    DateTimeOffset? UpdatedAtUtc);
