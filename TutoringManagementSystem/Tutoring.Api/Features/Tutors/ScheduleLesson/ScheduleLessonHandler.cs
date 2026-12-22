using Tutoring.Api.Features.Common.Authorization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Tutors.Exceptions;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Tutors.ScheduleLesson;

public sealed class ScheduleLessonHandler(
    TutoringDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ScheduleLessonHandler> logger)
    : IRequestHandler<ScheduleLessonCommand, ScheduleLessonResponse>
{
    public async Task<ScheduleLessonResponse> Handle(
        ScheduleLessonCommand request,
        CancellationToken cancellationToken)
    {
        var tutor = await dbContext.Tutors
            .AsNoTracking()
            .SingleOrDefaultAsync(
                tutor => tutor.UserAccountId == request.UserAccountId,
                cancellationToken);

        if (tutor is null)
        {
            throw new TutorNotFoundException(request.UserAccountId.Value);
        }

        var agreement = await dbContext.TutoringAgreements
            .ForTutor(tutor.Id)
            .AsNoTracking()
            .SingleOrDefaultAsync(
                agreement =>
                    agreement.Id == new TutoringAgreementId(request.TutoringAgreementId),
                cancellationToken);

        if (agreement is null)
        {
            throw new TutoringAgreementNotFoundByIdException(
                tutor.Id.Value,
                request.TutoringAgreementId);
        }

        if (agreement.Status != AgreementStatus.Active)
        {
            throw new TutoringAgreementNotActiveException(
                agreement.Id.Value);
        }

        if (request.DurationMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request.DurationMinutes),
                request.DurationMinutes,
                "Lesson duration must be greater than zero.");
        }

        var startsAtUtc = request.StartsAt.ToUniversalTime();
        var now = timeProvider.GetUtcNow();

        if (startsAtUtc <= now)
        {
            throw new ArgumentException(
                "Lesson start time must be in the future.",
                nameof(request.StartsAt));
        }

        var endsAtUtc = startsAtUtc.AddMinutes(request.DurationMinutes);

        var hasTimeConflict = await dbContext.Lessons
            .AsNoTracking()
            .AnyAsync(
                lesson =>
                    lesson.Agreement.TutorId == tutor.Id &&
                    lesson.Status == LessonStatus.Scheduled &&
                    lesson.TimeSlot.StartsAtUtc < endsAtUtc &&
                    lesson.TimeSlot.EndsAtUtc > startsAtUtc,
                cancellationToken);

        if (hasTimeConflict)
        {
            throw new LessonTimeConflictException(
                startsAtUtc,
                endsAtUtc);
        }

        var timeSlot = new TimeSlot(
            startsAtUtc,
            endsAtUtc);

        var lesson = new Lesson(
            agreement.Id,
            timeSlot,
            now,
            plannedTopic: request.Topic);

        dbContext.Lessons.Add(lesson);

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Lesson scheduled. LessonId: {LessonId}, TutorId: {TutorId}, TutoringAgreementId: {TutoringAgreementId}, StartsAtUtc: {StartsAtUtc}, EndsAtUtc: {EndsAtUtc}, TraceId: {TraceId}",
            lesson.Id.Value,
            tutor.Id.Value,
            agreement.Id.Value,
            startsAtUtc,
            endsAtUtc,
            request.RequestMetadata.TraceId);

        return new ScheduleLessonResponse(lesson.Id.Value);
    }
}
