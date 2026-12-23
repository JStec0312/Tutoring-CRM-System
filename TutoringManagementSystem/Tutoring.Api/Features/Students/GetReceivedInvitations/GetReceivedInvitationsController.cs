using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Students.GetReceivedInvitations;

[ApiController]
[Authorize(Roles = nameof(UserRole.Student))]
[Route("api/students/me/invitations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GetReceivedInvitationsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReceivedInvitationResponse>>> Get(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }
        return Ok(await sender.Send(new GetReceivedInvitationsQuery(new UserAccountId(accountId)), cancellationToken));
    }
}
