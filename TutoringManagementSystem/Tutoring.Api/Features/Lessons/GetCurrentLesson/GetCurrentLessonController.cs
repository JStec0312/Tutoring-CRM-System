using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Lessons.GetCurrentLesson;

[ApiController]
[Authorize(Roles = nameof(UserRole.Tutor) + "," + nameof(UserRole.Student))]
[Route("api/lessons/current")]
public sealed class GetCurrentLessonController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<CurrentLessonResponse>> Get(
        [FromQuery] bool tutorOnly, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }

        if (tutorOnly)
        {
            if (!User.IsInRole(nameof(UserRole.Tutor))) return Forbid();
        }
        else
        {
            if (!User.IsInRole(nameof(UserRole.Student))) return Forbid();
        }

        var metadata = new RequestMetadata(HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier);
        return Ok(await sender.Send(new GetCurrentLessonQuery(new UserAccountId(accountId), tutorOnly, metadata),
            cancellationToken));
    }
}
