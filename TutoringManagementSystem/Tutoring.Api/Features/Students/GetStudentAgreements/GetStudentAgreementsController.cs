using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Students.GetStudentAgreements;

[ApiController]
[Authorize(Roles = nameof(UserRole.Student) + "," + nameof(UserRole.Parent))]
[Route("api/students/me")]
public sealed class GetStudentAgreementsController(ISender sender) : ControllerBase
{
    [Authorize(Roles = nameof(UserRole.Student))]
    [HttpGet("agreements")]
    public async Task<ActionResult<IReadOnlyList<StudentAgreementResponse>>> Get(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }

        return Ok(await sender.Send(new GetStudentAgreementsQuery(new UserAccountId(accountId)), cancellationToken));
    }

    [Authorize(Roles = nameof(UserRole.Parent))]
    [HttpGet("/api/parents/me/students/{studentId:guid}/agreements")]
    public async Task<ActionResult<IReadOnlyList<StudentAgreementResponse>>> GetForParent(
        Guid studentId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result = await sender.Send(new GetStudentAgreementsQuery(
            new UserAccountId(accountId), studentId), cancellationToken);
        return Ok(result);
    }
}
