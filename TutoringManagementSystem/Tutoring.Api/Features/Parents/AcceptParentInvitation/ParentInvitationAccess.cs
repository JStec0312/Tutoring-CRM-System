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
        string token, DateTimeOffset now, CancellationToken cancellationToken, Guid? invitationId = null)
    {
        var invitations = db.ParentInvitations.AsNoTracking().Include(invitation => invitation.ParentAccount).AsQueryable();
        if (invitationId.HasValue)
        {
            var id = new ParentInvitationId(invitationId.Value);
            invitations = invitations.Where(invitation => invitation.Id == id);
        }
        else
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            invitations = invitations.Where(invitation => invitation.TokenHash == hash);
        }
        var invitation = await invitations.SingleOrDefaultAsync(cancellationToken);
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
