using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Tutoring.Api.Features.Auth.GetParentalConsent;

[ApiController]
[AllowAnonymous]
[Route("api/auth/parental-consent")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GetParentalConsentController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<GetParentalConsentResponse>> Get([FromQuery] string token, CancellationToken cancellationToken)
    {
        return Ok(await sender.Send(new GetParentalConsentQuery(token), cancellationToken));
    }
}
