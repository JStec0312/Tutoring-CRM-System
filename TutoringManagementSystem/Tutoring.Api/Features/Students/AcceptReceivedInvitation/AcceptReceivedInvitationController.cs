using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Students.AcceptReceivedInvitation;

[ApiController]
[Authorize(Roles = nameof(UserRole.Student))]
[Route("api/students/me/invitations")]
public sealed class AcceptReceivedInvitationController(ISender sender) : ControllerBase
{
    [HttpPost("{invitationId:guid}/accept")]
    public async Task<IActionResult> Accept(Guid invitationId, AcceptReceivedInvitationRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }
        var metadata = new RequestMetadata(HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier);
        await sender.Send(new AcceptReceivedInvitationCommand(new UserAccountId(accountId), invitationId,
            request.Type, metadata), cancellationToken);
        return NoContent();
    }
}
