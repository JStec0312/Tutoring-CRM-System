using MediatR;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Infrastructure.Authentication.RefreshTokens;
using Microsoft.Extensions.Options;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.RefreshToken;

[ApiController]
[Route("api/auth/refresh")]
public sealed class RefreshController(
    ISender sender,
    IOptions<RefreshTokenOptions> refreshTokenOptions
    )
    : ControllerBase
{
    private readonly RefreshTokenOptions _options =
        refreshTokenOptions.Value;

    [HttpPost]
    public async Task<ActionResult<RefreshTokenResponse>> Refresh(
        CancellationToken cancellationToken)
    {
        var refreshToken =
            Request.Cookies[
                _options.RefreshTokenCookieName];

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new InvalidRefreshTokenException();
        }
        RequestMetadata metadata = new RequestMetadata(
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent: Request.Headers.UserAgent.ToString(),
            TraceId: HttpContext.TraceIdentifier);
        var command = new RefreshTokenCommand(
            RefreshToken: refreshToken,
            Metadata: metadata);

        RefreshTokenHandlerResult result = await sender.Send(
            command,
            cancellationToken);

        Response.Cookies.Append(
            _options.RefreshTokenCookieName,
            result.RefreshToken,
            new CookieOptions
            {
                HttpOnly =
                    _options.HttpOnlyRefreshTokenCookie,

                Secure =
                    _options.SecureRefreshTokenCookie,

                SameSite = ResolveSameSiteMode(),

                Expires =
                    result.RefreshTokenExpiresAt,

                Path =
                    _options.RefreshTokenPath
            });

        return Ok(new RefreshTokenResponse(
            AccessToken: result.AccessToken,
            ExpiresAt: result.ExpiresAt));
    }

    public SameSiteMode ResolveSameSiteMode()
    {
        string mode = _options.SameSiteRefreshTokenCookie;
        return mode switch
        {
            "None" => SameSiteMode.None,
            "Lax" => SameSiteMode.Lax,
            "Strict" => SameSiteMode.Strict,
            _ => SameSiteMode.Unspecified
        };

    }
}