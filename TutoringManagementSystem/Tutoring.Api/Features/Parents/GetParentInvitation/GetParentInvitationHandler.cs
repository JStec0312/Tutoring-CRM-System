using MediatR;
using Tutoring.Api.Features.Parents.AcceptParentInvitation;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Parents.GetParentInvitation;

public sealed class GetParentInvitationHandler(TutoringDbContext db, TimeProvider timeProvider)
    : IRequestHandler<GetParentInvitationQuery, ParentInvitationResponse>
{
    public async Task<ParentInvitationResponse> Handle(GetParentInvitationQuery request, CancellationToken cancellationToken)
    {
        var invitation = await ParentInvitationAccess.LoadAsync(db, request.StudentAccountId, request.Token,
            timeProvider.GetUtcNow(), cancellationToken);
        return new ParentInvitationResponse(invitation.ParentAccount.Profile.UserName, invitation.ValidUntilUtc);
    }
}
