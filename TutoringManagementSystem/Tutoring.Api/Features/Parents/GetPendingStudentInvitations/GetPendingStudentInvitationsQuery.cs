using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Parents.GetPendingStudentInvitations;

public sealed record GetPendingStudentInvitationsQuery(UserAccountId AccountId)
    : IRequest<IReadOnlyList<PendingParentInvitationResponse>>;
