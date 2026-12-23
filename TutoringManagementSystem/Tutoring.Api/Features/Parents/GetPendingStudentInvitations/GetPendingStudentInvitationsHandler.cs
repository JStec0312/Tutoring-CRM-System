using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Parents.GetPendingStudentInvitations;

public sealed class GetPendingStudentInvitationsHandler(TutoringDbContext db, TimeProvider clock)
    : IRequestHandler<GetPendingStudentInvitationsQuery, IReadOnlyList<PendingParentInvitationResponse>>
{
    public async Task<IReadOnlyList<PendingParentInvitationResponse>> Handle(
        GetPendingStudentInvitationsQuery request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return await db.ParentInvitations.AsNoTracking()
            .Where(invitation => invitation.ParentAccountId == request.AccountId && invitation.ValidUntilUtc > now &&
                (invitation.Status == InvitationStatus.Created || invitation.Status == InvitationStatus.Sent) &&
                !db.ParentStudentLinks.Any(link => link.ParentAccountId == request.AccountId &&
                    link.Student.Account != null && link.Student.Account.Email.Value == invitation.Recipient.Value))
            .OrderByDescending(invitation => invitation.CreatedAtUtc).ThenBy(invitation => invitation.Id)
            .Select(invitation => new PendingParentInvitationResponse(invitation.Id.Value, invitation.Recipient.Value, invitation.ValidUntilUtc))
            .ToListAsync(cancellationToken);
    }
}
