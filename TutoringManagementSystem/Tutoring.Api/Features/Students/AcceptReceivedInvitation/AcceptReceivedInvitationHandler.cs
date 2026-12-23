using MediatR;
using Tutoring.Api.Features.Parents.AcceptParentInvitation;
using Tutoring.Api.Features.Students.AcceptStudentInvitation;

namespace Tutoring.Api.Features.Students.AcceptReceivedInvitation;

public sealed class AcceptReceivedInvitationHandler(ISender sender) : IRequestHandler<AcceptReceivedInvitationCommand>
{
    public async Task Handle(AcceptReceivedInvitationCommand request, CancellationToken cancellationToken)
    {
        if (request.Type == "Tutor")
        {
            await sender.Send(new AcceptStudentInvitationCommand(request.AccountId, string.Empty,
                request.Metadata, request.InvitationId), cancellationToken);
        }
        else if (request.Type == "Parent")
        {
            await sender.Send(new AcceptParentInvitationCommand(request.AccountId, string.Empty,
                request.InvitationId), cancellationToken);
        }
        else
        {
            throw new ArgumentException("Select Tutor or Parent invitation type.", nameof(request.Type));
        }
    }
}
