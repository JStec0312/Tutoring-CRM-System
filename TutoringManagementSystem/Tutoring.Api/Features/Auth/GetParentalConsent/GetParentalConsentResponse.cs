namespace Tutoring.Api.Features.Auth.GetParentalConsent;

public sealed record GetParentalConsentResponse(string StudentEmail, string ConsentText, string ConsentVersion);
