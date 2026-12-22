using MediatR;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.RegisterTutor;

[ApiController]
[Route("api/auth/register/tutor")]
public sealed class RegisterTutorController(
    ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<RegisterTutorResponse>> Register(
        [FromBody] RegisterTutorRequest request,
        CancellationToken cancellationToken)
    {
        var metadata = new RequestMetadata(
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent: Request.Headers.UserAgent.ToString(),
            TraceId: HttpContext.TraceIdentifier);

        var command = new RegisterTutorCommand(
            Email: request.Email,
            Password: request.Password,
            UserName: request.UserName,
            Metadata: metadata
        );

        var response = await sender.Send(
            command,
            cancellationToken);

        return Created(
            $"/api/users/{response.UserId}",
            response);
    }
}
