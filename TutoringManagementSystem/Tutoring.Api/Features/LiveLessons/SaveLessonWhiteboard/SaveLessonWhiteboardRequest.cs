namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

public sealed record SaveLessonWhiteboardRequest(string? SceneJson, long? ExpectedVersion);
