using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;
namespace Tutoring.Api.Features.Parents.AcceptParentInvitation;

[ApiController]
[Authorize(Roles = nameof(UserRole.Student))]
[Route("api/parent-invitations")]
public sealed class AcceptParentInvitationController(ISender sender) : ControllerBase
{
    [HttpPost("{token}/accept")]
    public async Task<ActionResult<AcceptParentInvitationResponse>> Accept(string token, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId))
        {
            return Unauthorized();
        }
        return Ok(await sender.Send(new AcceptParentInvitationCommand(new UserAccountId(accountId), token), cancellationToken));
    }
}
