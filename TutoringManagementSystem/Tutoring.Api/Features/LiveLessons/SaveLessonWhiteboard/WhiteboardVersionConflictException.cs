using Tutoring.Api.Features.Common.Exceptions;

namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

public sealed class WhiteboardVersionConflictException() : ConflictException(
    "Lessons.WhiteboardVersionConflict",
    "The whiteboard changed while you were editing. Reload and merge the latest scene before saving again.");
