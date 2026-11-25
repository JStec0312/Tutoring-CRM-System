using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Common.Authorization;
using Tutoring.Api.Features.Lessons.Exceptions;
using Tutoring.Api.Features.LiveLessons.JoinVideoCall;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.LiveKit;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.LiveLessons.GetVideoCallPresence;

public sealed class GetVideoCallPresenceHandler(TutoringDbContext db, ILiveKitRoomReader rooms)
    : IRequestHandler<GetVideoCallPresenceQuery, GetVideoCallPresenceResponse>
{
    public async Task<GetVideoCallPresenceResponse> Handle(GetVideoCallPresenceQuery request, CancellationToken cancellationToken)
    {
        var lessonId = new LessonId(request.LessonId);
        var lesson = await db.Lessons.AsNoTracking().ForParticipant(request.AccountId)
            .Where(lesson => lesson.Id == lessonId)
            .Select(lesson => new {
                lesson.Status,
                TutorAccountId = lesson.Agreement.Tutor.UserAccountId,
                StudentAccountId = lesson.Agreement.Student.UserAccountId,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (lesson is null) throw new LessonNotFoundForUserException(request.LessonId);
        if (lesson.Status != LessonStatus.InProgress) throw new LessonVideoCallUnavailableException();

        UserAccountId? otherAccountId;
        if (lesson.TutorAccountId == request.AccountId) otherAccountId = lesson.StudentAccountId;
        else otherAccountId = lesson.TutorAccountId;
        if (otherAccountId is null) return new GetVideoCallPresenceResponse(false);
        var participants = await rooms.GetActiveParticipantIdentitiesAsync($"lesson-{request.LessonId:N}", cancellationToken);
        return new GetVideoCallPresenceResponse(participants.Contains(otherAccountId.Value.Value.ToString()));
    }
}
