using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.GetVideoCallPresence;

[ApiController]
[Authorize(Roles = nameof(UserRole.Tutor) + "," + nameof(UserRole.Student))]
[Route("api/lessons/{lessonId:guid}/video-call/presence")]
public sealed class GetVideoCallPresenceController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<GetVideoCallPresenceResponse>> Get(Guid lessonId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
            return Unauthorized();

        return Ok(await sender.Send(new GetVideoCallPresenceQuery(new UserAccountId(accountId), lessonId), cancellationToken));
    }
}
