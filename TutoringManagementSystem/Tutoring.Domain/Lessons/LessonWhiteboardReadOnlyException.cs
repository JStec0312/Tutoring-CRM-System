using Tutoring.Domain.Common.Exceptions;

namespace Tutoring.Domain.Lessons;

public sealed class LessonWhiteboardReadOnlyException() : DomainException(
    "Lessons.WhiteboardReadOnly",
    "The whiteboard can only be edited while the lesson is in progress.");
