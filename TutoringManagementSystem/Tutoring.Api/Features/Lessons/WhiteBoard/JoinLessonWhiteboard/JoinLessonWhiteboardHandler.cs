using Tutoring.Api.Features.LiveLessons.Whiteboard;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Common.Authorization;
using Tutoring.Api.Features.Lessons.Exceptions;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.LiveLessons.WhiteBoard.JoinLessonWhiteboard;

public sealed class JoinLessonWhiteboardHandler(
    TutoringDbContext db,
    IHubContext<LessonWhiteboardHub> hubContext,
    ILogger<JoinLessonWhiteboardHandler> logger)
    : IRequestHandler<
        JoinLessonWhiteboardCommand,
        JoinLessonWhiteboardResponse>
{
    public async Task<JoinLessonWhiteboardResponse> Handle(
        JoinLessonWhiteboardCommand request,
        CancellationToken cancellationToken)
    {
        var lessonId = new LessonId(request.LessonId);

        var lesson = await db.Lessons
            .AsNoTracking()
            .ForParticipant(request.AccountId)
            .SingleOrDefaultAsync(
                lesson => lesson.Id == lessonId,
                cancellationToken);

        if (lesson is null)
        {
            throw new LessonNotFoundForUserException(request.LessonId);
        }

        await hubContext.Groups.AddToGroupAsync(
            request.ConnectionId,
            LessonWhiteboardHub.GroupName(request.LessonId),
            cancellationToken);

        logger.LogInformation(
            "Joined lesson whiteboard. LessonId: {LessonId}, AccountId: {AccountId}, ConnectionId: {ConnectionId}, RequestMetadata: {RequestMetadata}",
            request.LessonId,
            request.AccountId.Value,
            request.ConnectionId,
            request.RequestMetadata);

        return new JoinLessonWhiteboardResponse(
            request.LessonId,
            lesson.Status == LessonStatus.InProgress);
    }
}