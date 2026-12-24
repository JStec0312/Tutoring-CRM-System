using MediatR;

namespace Tutoring.Api.Features.Auth.DecideParentalConsent;

public sealed record DecideParentalConsentCommand(string Token, bool? Accepted, string ConsentVersion) : IRequest;
