using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Parents.AcceptParentInvitation;

public sealed record AcceptParentInvitationCommand(UserAccountId StudentAccountId, string Token) : IRequest<AcceptParentInvitationResponse>;
