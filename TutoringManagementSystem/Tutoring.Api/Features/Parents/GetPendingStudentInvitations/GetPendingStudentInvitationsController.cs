using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Parents.GetPendingStudentInvitations;

[ApiController]
[Authorize(Roles = nameof(UserRole.Parent))]
[Route("api/parents/me/student-invitations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GetPendingStudentInvitationsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PendingParentInvitationResponse>>> Get(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }
        var result = await sender.Send(new GetPendingStudentInvitationsQuery(new UserAccountId(accountId)), cancellationToken);
        return Ok(result);
    }
}
