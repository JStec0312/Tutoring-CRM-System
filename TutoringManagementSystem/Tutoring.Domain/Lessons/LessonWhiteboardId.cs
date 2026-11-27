using Tutoring.Domain.Common;

namespace Tutoring.Domain.Lessons;

public readonly record struct LessonWhiteboardId(Guid Value)
    : DomainId<LessonWhiteboardId>
{
    public static LessonWhiteboardId New() => new(Guid.NewGuid());
}