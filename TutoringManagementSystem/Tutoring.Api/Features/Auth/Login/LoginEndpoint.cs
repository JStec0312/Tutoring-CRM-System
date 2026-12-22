using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Infrastructure.Authentication.RefreshTokens;

namespace Tutoring.Api.Features.Auth.Login;

[ApiController]
[Route("api/auth/login")]
public sealed class LoginController(
    ISender sender, IOptions<RefreshTokenOptions> refreshTokenOptions) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var metadata = new RequestMetadata(
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent: Request.Headers.UserAgent.ToString(),
            TraceId: HttpContext.TraceIdentifier);

        var command = new LoginCommand(
            Email: request.Email,
            Password: request.Password,
            Metadata: metadata
        );

        LoginHandlerResult response = await sender.Send(
            command,
            cancellationToken);
        LoginRefreshTokenCookie.Append(Response, refreshTokenOptions.Value, response);

        return Ok(new LoginResponse(
            AccessToken: response.AccessToken,
            ExpiresAt: response.ExpiresAt
        ));
    }
}