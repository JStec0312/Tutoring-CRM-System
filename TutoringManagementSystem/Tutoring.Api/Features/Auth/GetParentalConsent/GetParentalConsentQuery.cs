using MediatR;

namespace Tutoring.Api.Features.Auth.GetParentalConsent;

public sealed record GetParentalConsentQuery(string Token) : IRequest<GetParentalConsentResponse>;
