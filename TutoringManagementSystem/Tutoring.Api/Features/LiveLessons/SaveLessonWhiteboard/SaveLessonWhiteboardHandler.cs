using MediatR;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Common.Authorization;
using Tutoring.Api.Features.Lessons.Exceptions;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

public sealed class SaveLessonWhiteboardHandler(
    TutoringDbContext db,
    TimeProvider timeProvider,
    ILogger<SaveLessonWhiteboardHandler> logger)
    : IRequestHandler<SaveLessonWhiteboardCommand, SaveLessonWhiteboardResponse>
{
    public async Task<SaveLessonWhiteboardResponse> Handle(
        SaveLessonWhiteboardCommand request,
        CancellationToken cancellationToken)
    {
        if (request.ExpectedVersion is null || request.ExpectedVersion < 0)
        {
            throw new ArgumentException("ExpectedVersion is required and cannot be negative.");
        }
        WhiteboardSceneValidator.Validate(request.SceneJson);

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var lessonId = new LessonId(request.LessonId);
            // UPDLOCK is held until commit. It serializes saves for this lesson and
            // prevents completion between checking the status and saving the scene.
            var lesson = await db.Lessons
                .FromSql($"SELECT * FROM [dbo].[Lessons] WITH (UPDLOCK) WHERE [Id] = {request.LessonId}")
                .AsNoTracking()
                .ForParticipant(request.AccountId)
                .SingleOrDefaultAsync(lesson => lesson.Id == lessonId, cancellationToken);

            if (lesson is null)
            {
                throw new LessonNotFoundForUserException(request.LessonId);
            }
            lesson.EnsureWhiteboardCanBeEdited();

            var whiteboard = await db.LessonWhiteboards
                .SingleOrDefaultAsync(whiteboard => whiteboard.LessonId == lessonId, cancellationToken);

            var currentVersion = whiteboard?.Version ?? 0;
            if (request.ExpectedVersion != currentVersion)
            {
                throw new WhiteboardVersionConflictException();
            }

            var nowUtc = timeProvider.GetUtcNow();
            if (whiteboard is null)
            {
                whiteboard = new LessonWhiteboard(lessonId, nowUtc);
                db.LessonWhiteboards.Add(whiteboard);
            }

            whiteboard.UpdateScene(request.SceneJson!, nowUtc);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation(
                "Lesson whiteboard saved. LessonId: {LessonId}, AccountId: {AccountId}, Version: {Version}, RequestMetadata: {RequestMetadata}",
                request.LessonId, request.AccountId.Value, whiteboard.Version, request.RequestMetadata);

            return new SaveLessonWhiteboardResponse(request.LessonId, whiteboard.Version, whiteboard.UpdatedAtUtc);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new WhiteboardVersionConflictException();
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // The unique index also protects against inserts outside this slice.
            throw new WhiteboardVersionConflictException();
        }
    }
}
