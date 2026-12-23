using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Students.GetReceivedInvitations;

public sealed record GetReceivedInvitationsQuery(UserAccountId AccountId) : IRequest<IReadOnlyList<ReceivedInvitationResponse>>;
