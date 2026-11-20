namespace Tutoring.Api.Features.Lessons.GetCurrentLesson;

// Lesson is null when no lesson is in progress.
public sealed record CurrentLessonResponse(CurrentLessonItemResponse? Lesson);

public sealed record CurrentLessonItemResponse(Guid LessonId, Guid TutoringAgreementId, string Subject,
    DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc, string StudentDisplayName,
    string? TutorFirstName, string? TutorLastName);
