using MediatR;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.ResetPassword;

[ApiController]
[Route("api/auth/password-reset")]
public sealed class ResetPasswordController(
    ISender sender)
    : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var metadata = new RequestMetadata(
            IpAddress:
                HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent:
                Request.Headers.UserAgent.ToString(),
            TraceId:
                HttpContext.TraceIdentifier);

        await sender.Send(
            new ResetPasswordCommand(
                request.Token,
                request.NewPassword,
                metadata),
            cancellationToken);

        return NoContent();
    }
}