using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Api.Features.Lessons.Exceptions;
using Tutoring.Api.Features.LiveLessons.WhiteBoard.JoinLessonWhiteboard;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.Whiteboard;

[Authorize(Roles = nameof(UserRole.Tutor) + "," + nameof(UserRole.Student))]
public sealed class LessonWhiteboardHub(ISender sender) : Hub
{
    public const string Route = "/api/hubs/lesson-whiteboard";

    public async Task<JoinLessonWhiteboardResponse> JoinLesson(
        Guid lessonId)
    {
        if (
            !Guid.TryParse(
                Context.User?.FindFirst("sub")?.Value,
                out var accountId) ||
            accountId == Guid.Empty
        )
        {
            throw new HubException("Auth.InvalidAccount");
        }

        var httpContext = Context.GetHttpContext();

        var metadata = new RequestMetadata(
            httpContext?.Connection.RemoteIpAddress?.ToString(),
            httpContext?.Request.Headers.UserAgent.ToString(),
            httpContext?.TraceIdentifier);

        try
        {
            return await sender.Send(
                new JoinLessonWhiteboardCommand(
                    new UserAccountId(accountId),
                    lessonId,
                    Context.ConnectionId,
                    metadata),
                Context.ConnectionAborted);
        }
        catch (LessonNotFoundForUserException exception)
        {
            throw new HubException(exception.Code);
        }
    }

    internal static string GroupName(Guid lessonId)
    {
        return $"whiteboard:{lessonId:N}";
    }
}