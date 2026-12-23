using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Students.Exceptions;
using Tutoring.Domain.Identity;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Domain.Students;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Students.GetReceivedInvitations;

public sealed class GetReceivedInvitationsHandler(TutoringDbContext db, TimeProvider timeProvider)
    : IRequestHandler<GetReceivedInvitationsQuery, IReadOnlyList<ReceivedInvitationResponse>>
{
    public async Task<IReadOnlyList<ReceivedInvitationResponse>> Handle(
        GetReceivedInvitationsQuery request, CancellationToken cancellationToken)
    {
        var email = await db.Students.AsNoTracking().Where(student => student.UserAccountId == request.AccountId &&
                student.Status == StudentStatus.Active && student.Account != null && student.Account.Status == AccountStatus.Active)
            .Select(student => student.Account!.Email.Value).SingleOrDefaultAsync(cancellationToken);
        if (email is null)
        {
            throw new StudentNotFoundException(request.AccountId.Value);
        }
        var now = timeProvider.GetUtcNow();
        var tutors = await db.StudentInvitations.AsNoTracking().Where(invitation => invitation.Recipient.Value == email &&
                invitation.ValidUntilUtc > now && (invitation.Status == InvitationStatus.Created || invitation.Status == InvitationStatus.Sent) &&
                invitation.Tutor.Account.Status == AccountStatus.Active &&
                !db.TutoringAgreements.Any(agreement => agreement.TutorId == invitation.TutorId &&
                    agreement.Student.UserAccountId == request.AccountId && agreement.Status != AgreementStatus.Ended))
            .Select(invitation => new ReceivedInvitationResponse(invitation.Id.Value, "Tutor", invitation.Tutor.Account.Profile.UserName,
                invitation.Title.Value, invitation.Subject.Name, invitation.CreatedAtUtc, invitation.ValidUntilUtc))
            .ToListAsync(cancellationToken);
        var parents = await db.ParentInvitations.AsNoTracking().Where(invitation => invitation.Recipient.Value == email &&
                invitation.ValidUntilUtc > now && (invitation.Status == InvitationStatus.Created || invitation.Status == InvitationStatus.Sent) &&
                invitation.ParentAccount.Status == AccountStatus.Active &&
                !db.ParentStudentLinks.Any(link => link.ParentAccountId == invitation.ParentAccountId && link.Student.UserAccountId == request.AccountId))
            .Select(invitation => new ReceivedInvitationResponse(invitation.Id.Value, "Parent", invitation.ParentAccount.Profile.UserName,
                null, null, invitation.CreatedAtUtc, invitation.ValidUntilUtc))
            .ToListAsync(cancellationToken);
        return tutors.Concat(parents).OrderByDescending(invitation => invitation.CreatedAtUtc)
            .ThenBy(invitation => invitation.Type).ThenBy(invitation => invitation.InvitationId).ToList();
    }
}
