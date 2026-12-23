using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Parents.Exceptions;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Parents;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Parents.AcceptParentInvitation;

internal static class ParentInvitationAccess
{
    public static async Task<ParentInvitation> LoadAsync(TutoringDbContext db, UserAccountId accountId,
        string token, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var invitation = await db.ParentInvitations.AsNoTracking().Include(x => x.ParentAccount)
            .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (invitation is null)
        {
            throw new ParentInvitationNotFoundException();
        }
        if (invitation.ValidUntilUtc <= now ||
            invitation.Status is not (InvitationStatus.Created or InvitationStatus.Sent) ||
            invitation.ParentAccount.Status != AccountStatus.Active)
        {
            throw new ParentInvitationUnavailableException();
        }
        var email = await db.UserAccounts.Where(x => x.Id == accountId && x.Status == AccountStatus.Active)
            .Select(x => x.Email.Value).SingleOrDefaultAsync(cancellationToken);
        if (!string.Equals(email, invitation.Recipient.Value, StringComparison.OrdinalIgnoreCase))
        {
            throw new ParentInvitationRecipientMismatchException();
        }
        return invitation;
    }
}
