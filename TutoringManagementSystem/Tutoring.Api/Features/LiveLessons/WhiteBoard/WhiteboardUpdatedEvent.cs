namespace Tutoring.Api.Features.LiveLessons.Whiteboard;

public sealed record WhiteboardUpdatedEvent(
    Guid LessonId,
    string SceneJson,
    long Version,
    DateTimeOffset UpdatedAtUtc);
