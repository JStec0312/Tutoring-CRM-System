namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

public sealed record SaveLessonWhiteboardResponse(Guid LessonId, long Version, DateTimeOffset UpdatedAtUtc);
