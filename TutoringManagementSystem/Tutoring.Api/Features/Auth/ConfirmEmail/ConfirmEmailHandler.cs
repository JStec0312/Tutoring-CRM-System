using System.Security.Cryptography;
using MediatR;
using Tutoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text;
using Tutoring.Api.Features.Auth.Exceptions;

namespace Tutoring.Api.Features.Auth.ConfirmEmail;

public sealed class ConfirmEmailHandler(
    TutoringDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ConfirmEmailHandler> logger)
    : IRequestHandler<ConfirmEmailCommand>
{
    public async Task Handle(
        ConfirmEmailCommand request,
        CancellationToken cancellationToken)
    {
        var tokenHash = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(request.Token)));

        var verificationToken =
            await dbContext.EmailVerificationTokens
                .SingleOrDefaultAsync(
                    x => x.TokenHash == tokenHash,
                    cancellationToken);

        if (verificationToken is null)
        {
            throw new InvalidEmailVerificationTokenException();
        }

        var now = timeProvider.GetUtcNow();

        if (verificationToken.IsUsed ||
            verificationToken.ExpiresAtUtc <= now)
        {
            throw new InvalidEmailVerificationTokenException();
        }

        var user = await dbContext.UserAccounts
            .SingleAsync(
                x => x.Id == verificationToken.UserAccountId,
                cancellationToken);

        user.Activate();

        verificationToken.MarkAsUsed(now);

        await dbContext.SaveChangesAsync(
            cancellationToken);

        logger.LogInformation("Email confirmed. UserId: {UserId}, TraceId: {TraceId}",
            user.Id.Value, request.requestMetadata.TraceId);
    }
}