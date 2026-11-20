using Tutoring.Domain.Common.Exceptions;

namespace Tutoring.Domain.Lessons;

public sealed class CanNotStartLessonAfterEndException : DomainException
{
    public CanNotStartLessonAfterEndException()
        : base(
            "Lessons.CannotBeStartedAfterEnd",
            "Lesson cannot be started after its scheduled end time.")
    {
    }
}
