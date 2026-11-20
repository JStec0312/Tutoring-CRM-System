using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Lessons.GetCurrentLesson;

public sealed class GetCurrentLessonHandler(TutoringDbContext db, ILogger<GetCurrentLessonHandler> logger)
    : IRequestHandler<GetCurrentLessonQuery, CurrentLessonResponse>
{
    public async Task<CurrentLessonResponse> Handle(GetCurrentLessonQuery request, CancellationToken cancellationToken)
    {
        var lessons = db.Lessons.AsNoTracking().Where(lesson => lesson.Status == LessonStatus.InProgress);
        if (request.TutorOnly)
        {
            lessons = lessons.Where(lesson => lesson.Agreement.Tutor.UserAccountId == request.AccountId);
        }
        else
        {
            lessons = lessons.Where(lesson => lesson.Agreement.Student.UserAccountId == request.AccountId);
        }

        // An in-progress lesson stays current even after its planned end, until the tutor completes it.
        var current = await lessons
            .OrderBy(lesson => lesson.TimeSlot.StartsAtUtc)
            .Select(lesson => new CurrentLessonItemResponse(lesson.Id.Value, lesson.TutoringAgreementId.Value,
                lesson.Agreement.Subject.Name, lesson.TimeSlot.StartsAtUtc, lesson.TimeSlot.EndsAtUtc,
                lesson.Agreement.Student.DisplayName.Value, lesson.Agreement.Tutor.Account.Profile.FirstName,
                lesson.Agreement.Tutor.Account.Profile.LastName))
            .FirstOrDefaultAsync(cancellationToken);

        logger.LogInformation("Current lesson read. AccountId: {AccountId}, TutorOnly: {TutorOnly}, LessonId: {LessonId}, RequestMetadata: {RequestMetadata}",
            request.AccountId.Value, request.TutorOnly, current?.LessonId, request.RequestMetadata);
        return new CurrentLessonResponse(current);
    }
}
