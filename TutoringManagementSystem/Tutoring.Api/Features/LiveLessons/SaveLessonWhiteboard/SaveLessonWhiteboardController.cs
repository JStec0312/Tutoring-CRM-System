using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

[ApiController]
[Authorize(Roles = nameof(UserRole.Tutor) + "," + nameof(UserRole.Student))]
[Route("api/lessons/{lessonId:guid}/whiteboard")]
public sealed class SaveLessonWhiteboardController(ISender sender) : ControllerBase
{
    // The outer JSON escapes SceneJson, so its byte size can exceed the scene's character count.
    [HttpPut]
    [RequestSizeLimit(16 * 1024 * 1024)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<SaveLessonWhiteboardResponse>> Save(
        Guid lessonId,
        SaveLessonWhiteboardRequest request,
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
            new SaveLessonWhiteboardCommand(
                new UserAccountId(accountId), lessonId, request.SceneJson, request.ExpectedVersion, metadata),
            cancellationToken);

        return Ok(response);
    }
}
