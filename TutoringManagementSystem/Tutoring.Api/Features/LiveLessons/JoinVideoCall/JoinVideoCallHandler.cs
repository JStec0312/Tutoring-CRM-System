using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tutoring.Api.Features.Common.Authorization;
using Tutoring.Api.Features.Lessons.Exceptions;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Persistence;
using Tutoring.Infrastructure.LiveKit;

namespace Tutoring.Api.Features.LiveLessons.JoinVideoCall;

public sealed class JoinVideoCallHandler(
    TutoringDbContext dbContext,
    ILiveKitTokenGenerator tokenGenerator,
    IOptions<LiveKitOptions> liveKitOptions,
    TimeProvider timeProvider,
    ILogger<JoinVideoCallHandler> logger)
    : IRequestHandler<JoinVideoCallCommand, JoinVideoCallResponse>
{
    public async Task<JoinVideoCallResponse> Handle(
        JoinVideoCallCommand request,
        CancellationToken cancellationToken)
    {
        var lessonId = new LessonId(request.LessonId);
        var nowUtc = timeProvider.GetUtcNow();

        var lesson = await dbContext.Lessons
            .AsNoTracking()
            .ForParticipant(request.UserAccountId)
            .Where(lesson => lesson.Id == lessonId)
            .Select(lesson => new
            {
                lesson.Status,
                lesson.TimeSlot.StartsAtUtc,
                lesson.TimeSlot.EndsAtUtc
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (lesson is null)
        {
            logger.LogWarning(
                "Lesson not found or inaccessible for video call. UserAccountId: {UserAccountId}, LessonId: {LessonId}, RequestMetadata: {RequestMetadata}",
                request.UserAccountId.Value,
                request.LessonId,
                request.RequestMetadata);

            throw new LessonNotFoundForUserException(
                request.LessonId);
        }

        if (lesson.Status != LessonStatus.InProgress)
        {
            logger.LogWarning(
                "Video call unavailable. LessonId: {LessonId}, Status: {Status}, RequestMetadata: {RequestMetadata}",
                request.LessonId,
                lesson.Status,
                request.RequestMetadata);

            throw new LessonVideoCallUnavailableException();
        }

        var options = liveKitOptions.Value;

        var roomName = $"lesson-{lessonId.Value:N}";
        var expiresAtUtc = nowUtc.AddMinutes(
            options.TokenLifetimeMinutes);

        var userName = await dbContext.UserAccounts
            .AsNoTracking()
            .Where(account => account.Id == request.UserAccountId)
            .Select(account => account.Profile.UserName)
            .SingleAsync(cancellationToken);

        var accessToken = tokenGenerator.Generate(
            request.UserAccountId,
            userName,
            roomName,
            expiresAtUtc);

        logger.LogInformation(
            "LiveKit access token issued. LessonId: {LessonId}, UserAccountId: {UserAccountId}, ExpiresAtUtc: {ExpiresAtUtc}, RequestMetadata: {RequestMetadata}",
            request.LessonId,
            request.UserAccountId.Value,
            expiresAtUtc,
            request.RequestMetadata);

        return new JoinVideoCallResponse(
            options.PublicUrl,
            roomName,
            accessToken,
            expiresAtUtc);
    }
}