using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Parents.GetParentInvitation;

public sealed record GetParentInvitationQuery(UserAccountId StudentAccountId, string Token) : IRequest<ParentInvitationResponse>;
