using MediatR;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.RegisterParent;

[ApiController]
[Route("api/auth/register/parent")]
public sealed class RegisterParentController(
    ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<RegisterParentResponse>> Register(
        [FromBody] RegisterParentRequest request,
        CancellationToken cancellationToken)
    {
        var metadata = new RequestMetadata(
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent: Request.Headers.UserAgent.ToString(),
            TraceId: HttpContext.TraceIdentifier);

        var command = new RegisterParentCommand(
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