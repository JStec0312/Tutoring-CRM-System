using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.Authentication.ParentalConsent;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Auth.GetParentalConsent;

public sealed class GetParentalConsentHandler(TutoringDbContext dbContext, TimeProvider timeProvider)
    : IRequestHandler<GetParentalConsentQuery, GetParentalConsentResponse>
{
    public async Task<GetParentalConsentResponse> Handle(GetParentalConsentQuery request, CancellationToken cancellationToken)
    {
        var hash = ParentalConsentRequest.HashToken(request.Token);
        var token = await dbContext.ParentalConsentRequests.AsNoTracking()
            .SingleOrDefaultAsync(token => token.DecisionTokenHash == hash, cancellationToken);
        if (token is null)
        {
            throw new ArgumentException("The consent link is invalid or expired.");
        }
        token.EnsureUsable(timeProvider.GetUtcNow());
        var account = await dbContext.UserAccounts.AsNoTracking()
            .SingleAsync(account => account.Id == token.UserAccountId, cancellationToken);
        if (account.Status != AccountStatus.PendingActivation || account.ParentalConsent != ParentalConsentStatus.Pending)
        {
            throw new ArgumentException("This account is not awaiting parental consent.");
        }
        return new GetParentalConsentResponse(account.Email.Value, ParentalConsentText.Text, ParentalConsentText.Version);
    }
}
