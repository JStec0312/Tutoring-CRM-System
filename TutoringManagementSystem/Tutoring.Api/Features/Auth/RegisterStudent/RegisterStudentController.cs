using MediatR;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.RegisterStudent;

[ApiController]
[Route("api/auth/register/student")]
public sealed class RegisterStudentController(
    ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<RegisterStudentResponse>> Register(
        [FromBody] RegisterStudentRequest request,
        CancellationToken cancellationToken)
    {
        var metadata = new RequestMetadata(
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent: Request.Headers.UserAgent.ToString(),
            TraceId: HttpContext.TraceIdentifier);

        var command = new RegisterStudentCommand(
            Email: request.Email,
            Password: request.Password,
            UserName: request.UserName,
            Metadata: metadata,
            Is16OrOlder: request.Is16OrOlder,
            ParentEmail: request.ParentEmail
        );

        var response = await sender.Send(
            command,
            cancellationToken);

        return Created(
            $"/api/users/{response.UserId}",
            response);
    }
}
