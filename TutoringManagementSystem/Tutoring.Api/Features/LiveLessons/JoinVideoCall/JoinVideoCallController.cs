using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.JoinVideoCall;

[ApiController]
[Authorize(
    Roles = nameof(UserRole.Tutor) + "," +
            nameof(UserRole.Student))]
[Route("api/lessons")]
public sealed class JoinVideoCallController(
    ISender sender,
    ILogger<JoinVideoCallController> logger)
    : ControllerBase
{
    [HttpPost("{lessonId:guid}/video-call/join")]
    public async Task<ActionResult<JoinVideoCallResponse>> Join(
        [FromRoute] JoinVideoCallRequest request,
        CancellationToken cancellationToken)
    {
        var subject = User.FindFirst("sub")?.Value;

        if (!Guid.TryParse(subject, out var userAccountId)
            || userAccountId == Guid.Empty)
        {
            return Unauthorized();
        }

        var metadata = new RequestMetadata(
            IpAddress: HttpContext.Connection
                .RemoteIpAddress?.ToString(),
            UserAgent: Request.Headers
                .UserAgent.ToString(),
            TraceId: HttpContext.TraceIdentifier);

        logger.LogInformation(
            "Video call join requested. UserAccountId: {UserAccountId}, LessonId: {LessonId}, RequestMetadata: {RequestMetadata}",
            userAccountId,
            request.LessonId,
            metadata);

        var response = await sender.Send(
            new JoinVideoCallCommand(
                new UserAccountId(userAccountId),
                request.LessonId,
                metadata),
            cancellationToken);

        return Ok(response);
    }
}