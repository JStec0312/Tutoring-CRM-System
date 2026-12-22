using Tutoring.Api.Features.Common.Authorization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Tutors.Exceptions;
using Tutoring.Domain.Students;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Tutors.GetStudentLessonHistory;

public sealed class GetStudentLessonHistoryHandler(
    TutoringDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<GetStudentLessonHistoryHandler> logger)
    : IRequestHandler<
        GetStudentLessonHistoryQuery,
        IReadOnlyCollection<StudentLessonHistoryResponse>>
{
    public async Task<IReadOnlyCollection<StudentLessonHistoryResponse>> Handle(
        GetStudentLessonHistoryQuery request,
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

        var studentId = new StudentId(request.StudentId);

        logger.LogDebug("Retrieving lesson history. TutorId: {TutorId}, StudentId: {StudentId}, TraceId: {TraceId}",
            tutor.Id.Value,
            studentId.Value,
            request.RequestMetadata.TraceId);

        var hasAgreement = await dbContext.TutoringAgreements
            .AsNoTracking()
            .ForTutor(tutor.Id)
            .AnyAsync(
                agreement =>
                    agreement.StudentId == studentId,
                cancellationToken);

        if (!hasAgreement)
        {
            throw new TutoringAgreementNotFoundException(
                tutor.Id.Value,
                studentId.Value);
        }

        var nowUtc = timeProvider.GetUtcNow();

        var lessons = await dbContext.Lessons
            .AsNoTracking()
            .Where(lesson =>
                lesson.Agreement.TutorId == tutor.Id &&
                lesson.Agreement.StudentId == studentId &&
                lesson.TimeSlot.StartsAtUtc < nowUtc)
            .OrderByDescending(lesson => lesson.TimeSlot.StartsAtUtc)
            .Select(lesson => new StudentLessonHistoryResponse(
                lesson.Id.Value,
                lesson.TutoringAgreementId.Value,
                lesson.TimeSlot.StartsAtUtc,
                lesson.TimeSlot.EndsAtUtc,
                lesson.Status.ToString(),
                lesson.Agreement.Subject.Name,
                lesson.Agreement.AgreementTitle.Value,
                lesson.CancellationReason != null
                    ? lesson.CancellationReason.Text
                    : null,
                lesson.Note != null ? lesson.Note.Topic : null))
            .ToListAsync(cancellationToken);

        logger.LogDebug("Student lesson history retrieved. TutorId: {TutorId}, StudentId: {StudentId}, LessonCount: {LessonCount}, TraceId: {TraceId}",
            tutor.Id.Value,
            studentId.Value,
            lessons.Count,
            request.RequestMetadata.TraceId);

        return lessons;
    }
}
