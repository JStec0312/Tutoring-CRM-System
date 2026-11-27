using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Common.Authorization;
using Tutoring.Api.Features.Lessons.Exceptions;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.LiveLessons.GetLessonWhiteboard;

public sealed class GetLessonWhiteboardHandler(
    TutoringDbContext db,
    ILogger<GetLessonWhiteboardHandler> logger)
    : IRequestHandler<GetLessonWhiteboardQuery, GetLessonWhiteboardResponse>
{
    public async Task<GetLessonWhiteboardResponse> Handle(
        GetLessonWhiteboardQuery request,
        CancellationToken cancellationToken)
    {
        var lessonId = new LessonId(request.LessonId);
        var lesson = await db.Lessons
            .AsNoTracking()
            .ForParticipant(request.AccountId)
            .SingleOrDefaultAsync(lesson => lesson.Id == lessonId, cancellationToken);

        if (lesson is null)
        {
            throw new LessonNotFoundForUserException(request.LessonId);
        }

        var whiteboard = await db.LessonWhiteboards
            .AsNoTracking()
            .SingleOrDefaultAsync(whiteboard => whiteboard.LessonId == lessonId, cancellationToken);

        var sceneJson = """{"elements":[],"files":{}}""";
        long version = 0;
        DateTimeOffset? updatedAtUtc = null;

        if (whiteboard is not null)
        {
            sceneJson = whiteboard.SceneJson;
            version = whiteboard.Version;
            updatedAtUtc = whiteboard.UpdatedAtUtc;
        }

        logger.LogInformation(
            "Lesson whiteboard read. LessonId: {LessonId}, AccountId: {AccountId}, Version: {Version}, RequestMetadata: {RequestMetadata}",
            request.LessonId,
            request.AccountId.Value,
            version,
            request.RequestMetadata);

        return new GetLessonWhiteboardResponse(
            request.LessonId,
            sceneJson,
            version,
            lesson.Status == LessonStatus.InProgress,
            updatedAtUtc);
    }
}
