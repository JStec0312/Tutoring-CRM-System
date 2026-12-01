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

    private const string JoinedLessonKey = "LessonId";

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

        if (Context.Items.TryGetValue(JoinedLessonKey, out var joined) &&
            joined is Guid joinedLessonId && joinedLessonId != lessonId)
        {
            throw new HubException("Lessons.WhiteboardAlreadyJoined");
        }

        var httpContext = Context.GetHttpContext();

        var metadata = new RequestMetadata(
            httpContext?.Connection.RemoteIpAddress?.ToString(),
            httpContext?.Request.Headers.UserAgent.ToString(),
            httpContext?.TraceIdentifier);

        try
        {
            var response = await sender.Send(
                new JoinLessonWhiteboardCommand(
                    new UserAccountId(accountId),
                    lessonId,
                    Context.ConnectionId,
                    metadata),
                Context.ConnectionAborted);
            Context.Items[JoinedLessonKey] = lessonId;
            return response;
        }
        catch (LessonNotFoundForUserException exception)
        {
            throw new HubException(exception.Code);
        }
    }

    public Task MoveCursor(double x, double y)
    {
        var lessonId = GetJoinedLesson();
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            throw new HubException("Lessons.InvalidCursorPosition");
        }

        return Clients.OthersInGroup(GroupName(lessonId)).SendAsync(
            "CursorMoved", new { participantId = Context.ConnectionId, x, y },
            Context.ConnectionAborted);
    }

    public Task HideCursor()
    {
        return NotifyCursorHidden(GetJoinedLesson());
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        try
        {
            if (Context.Items.TryGetValue(JoinedLessonKey, out var joined) && joined is Guid lessonId)
            {
                await NotifyCursorHidden(lessonId);
            }
        }
        finally
        {
            await base.OnDisconnectedAsync(exception);
        }
    }

    private Guid GetJoinedLesson()
    {
        if (Context.Items.TryGetValue(JoinedLessonKey, out var joined) && joined is Guid lessonId)
        {
            return lessonId;
        }

        throw new HubException("Lessons.WhiteboardNotJoined");
    }

    private Task NotifyCursorHidden(Guid lessonId)
    {
        return Clients.OthersInGroup(GroupName(lessonId))
            .SendAsync("CursorHidden", Context.ConnectionId);
    }

    internal static string GroupName(Guid lessonId)
    {
        return $"whiteboard:{lessonId:N}";
    }
}