using MediatR;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Parents.Exceptions;
using Tutoring.Api.Features.Students.Exceptions;
using Tutoring.Domain.Parents;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Domain.Students;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Parents.AcceptParentInvitation;

public sealed class AcceptParentInvitationHandler(TutoringDbContext db, TimeProvider timeProvider)
    : IRequestHandler<AcceptParentInvitationCommand, AcceptParentInvitationResponse>
{
    public async Task<AcceptParentInvitationResponse> Handle(AcceptParentInvitationCommand request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var invitation = await ParentInvitationAccess.LoadAsync(db, request.StudentAccountId, request.Token, now, cancellationToken, request.InvitationId);
        var student = await db.Students.AsNoTracking().SingleOrDefaultAsync(x =>
            x.UserAccountId == request.StudentAccountId && x.Status == StudentStatus.Active, cancellationToken);
        if (student is null)
        {
            throw new StudentNotFoundException(request.StudentAccountId.Value);
        }
        if (await db.ParentStudentLinks.AnyAsync(x => x.ParentAccountId == invitation.ParentAccountId && x.StudentId == student.Id, cancellationToken))
        {
            throw new ParentStudentAlreadyLinkedException();
        }

        // Claim the invitation in the same transaction as the link to prevent concurrent reuse.
        var claimed = await db.ParentInvitations.Where(x => x.Id == invitation.Id && x.ValidUntilUtc > now &&
            (x.Status == InvitationStatus.Created || x.Status == InvitationStatus.Sent))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, InvitationStatus.Accepted), cancellationToken);
        if (claimed != 1)
        {
            throw new ParentInvitationUnavailableException();
        }
        db.ParentStudentLinks.Add(new ParentStudentLink(invitation.ParentAccountId, student.Id, now));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ParentStudentAlreadyLinkedException();
        }
        await transaction.CommitAsync(cancellationToken);
        return new AcceptParentInvitationResponse(student.Id.Value);
    }
}
