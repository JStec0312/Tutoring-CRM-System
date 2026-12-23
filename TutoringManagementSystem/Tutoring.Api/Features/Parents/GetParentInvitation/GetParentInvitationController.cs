using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Parents.GetParentInvitation;

[ApiController]
[Authorize(Roles = nameof(UserRole.Student))]
[Route("api/parent-invitations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GetParentInvitationController(ISender sender) : ControllerBase
{
    [HttpGet("{token}")]
    public async Task<ActionResult<ParentInvitationResponse>> Get(string token, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId))
        {
            return Unauthorized();
        }

        var result = await sender.Send(new GetParentInvitationQuery(new UserAccountId(accountId), token), cancellationToken);
        return Ok(result);
    }
}
