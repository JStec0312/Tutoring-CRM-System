using Tutoring.Domain.Common.Exceptions;

namespace Tutoring.Domain.Lessons;

public sealed class CanNotStartLessonException : DomainException
{
    public CanNotStartLessonException(LessonStatus currentStatus)
        : base(
            "Lessons.CannotBeStarted",
            $"Lesson with status '{currentStatus}' cannot be started.")
    {
    }
}
