using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Infrastructure.Authentication.ParentalConsent;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Auth.DecideParentalConsent;

public sealed class DecideParentalConsentHandler(TutoringDbContext dbContext, TimeProvider timeProvider)
    : IRequestHandler<DecideParentalConsentCommand>
{
    public async Task Handle(DecideParentalConsentCommand request, CancellationToken cancellationToken)
    {
        if (request.Accepted is null || request.ConsentVersion != ParentalConsentText.Version)
        {
            throw new ArgumentException("Read the current consent text and select accept or decline.");
        }
        var hash = ParentalConsentRequest.HashToken(request.Token);
        var now = timeProvider.GetUtcNow();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Consume once, even when two decisions arrive at the same time.
        var consumed = await dbContext.ParentalConsentRequests
            .Where(token => token.DecisionTokenHash == hash && token.UsedAtUtc == null && token.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.UsedAtUtc, now), cancellationToken);
        if (consumed != 1)
        {
            throw new ArgumentException("The consent link is invalid, expired or has already been used.");
        }
        var token = await dbContext.ParentalConsentRequests.AsNoTracking()
            .SingleAsync(token => token.DecisionTokenHash == hash, cancellationToken);
        var account = await dbContext.UserAccounts.SingleAsync(account => account.Id == token.UserAccountId, cancellationToken);
        account.RecordParentalDecision(request.Accepted.Value, request.ConsentVersion, now);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
