using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.Authentication.RefreshTokens;

namespace Tutoring.Api.Features.Users.DeleteAccount;

[ApiController]
[Authorize]
[Route("api/users/me")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DeleteAccountController(
    ISender sender,
    IOptions<RefreshTokenOptions> refreshTokenOptions) : ControllerBase
{
    [HttpDelete]
    public async Task<ActionResult<DeleteAccountResponse>> Delete(
        [FromBody] DeleteAccountRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }

        var response = await sender.Send(
            new DeleteAccountCommand(new UserAccountId(accountId), request.ConfirmDeletion), cancellationToken);

        var options = refreshTokenOptions.Value;
        Response.Cookies.Delete(options.RefreshTokenCookieName, new CookieOptions
        {
            HttpOnly = options.HttpOnlyRefreshTokenCookie,
            Secure = options.SecureRefreshTokenCookie,
            Path = options.RefreshTokenPath,
            SameSite = Enum.Parse<SameSiteMode>(options.SameSiteRefreshTokenCookie)
        });

        return Ok(response);
    }
}
