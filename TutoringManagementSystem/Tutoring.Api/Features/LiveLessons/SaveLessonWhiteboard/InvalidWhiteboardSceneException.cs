using Tutoring.Domain.Common.Exceptions;

namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

public sealed class InvalidWhiteboardSceneException() : UseCaseException(
    "Lessons.InvalidWhiteboardScene",
    "The whiteboard scene must contain valid elements and files and cannot exceed 2,000,000 characters.");
