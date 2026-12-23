using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Parents.GetConnections;

[ApiController]
[Authorize(Roles = nameof(UserRole.Parent))]
[Route("api/parents/me/students")]
public sealed class GetConnectionsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LinkedStudentResponse>>> Get(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId))
        {
            return Unauthorized();
        }

        var result = await sender.Send(new GetConnectionsQuery(new UserAccountId(accountId)), cancellationToken);
        return Ok(result);
    }
}
