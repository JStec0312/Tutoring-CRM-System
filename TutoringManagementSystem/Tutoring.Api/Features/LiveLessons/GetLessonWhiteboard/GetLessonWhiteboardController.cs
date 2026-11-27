using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.GetLessonWhiteboard;

[ApiController]
[Authorize(Roles = nameof(UserRole.Tutor) + "," + nameof(UserRole.Student))]
[Route("api/lessons/{lessonId:guid}/whiteboard")]
public sealed class GetLessonWhiteboardController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<GetLessonWhiteboardResponse>> Get(
        Guid lessonId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }

        var metadata = new RequestMetadata(
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            HttpContext.TraceIdentifier);

        var response = await sender.Send(
            new GetLessonWhiteboardQuery(new UserAccountId(accountId), lessonId, metadata),
            cancellationToken);

        return Ok(response);
    }
}
