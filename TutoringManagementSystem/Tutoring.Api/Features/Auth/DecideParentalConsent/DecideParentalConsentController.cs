using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Tutoring.Api.Features.Auth.DecideParentalConsent;

[ApiController]
[AllowAnonymous]
[Route("api/auth/parental-consent/decision")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DecideParentalConsentController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Decide([FromBody] DecideParentalConsentRequest request, CancellationToken cancellationToken)
    {
        await sender.Send(new DecideParentalConsentCommand(request.Token, request.Accepted, request.ConsentVersion), cancellationToken);
        return NoContent();
    }
}
