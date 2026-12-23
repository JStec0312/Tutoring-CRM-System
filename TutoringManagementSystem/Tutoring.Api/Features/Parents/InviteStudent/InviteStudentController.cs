using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;
namespace Tutoring.Api.Features.Parents.InviteStudent;

[ApiController]
[Authorize(Roles = nameof(UserRole.Parent))]
[Route("api/parents/me/student-invitations")]
public sealed class InviteStudentController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<InviteStudentResponse>> Invite(InviteStudentRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId))
        {
            return Unauthorized();
        }
        return Ok(await sender.Send(new InviteStudentCommand(new UserAccountId(accountId), request.Email), cancellationToken));
    }
}
