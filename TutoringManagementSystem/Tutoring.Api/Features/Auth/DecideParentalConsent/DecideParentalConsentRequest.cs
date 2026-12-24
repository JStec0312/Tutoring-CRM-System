using System.ComponentModel.DataAnnotations;

namespace Tutoring.Api.Features.Auth.DecideParentalConsent;

public sealed record DecideParentalConsentRequest(
    [Required, StringLength(64, MinimumLength = 64)] string Token,
    [Required] bool? Accepted,
    [Required, StringLength(50)] string ConsentVersion);
