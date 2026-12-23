using MediatR;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Students.AcceptReceivedInvitation;

public sealed record AcceptReceivedInvitationCommand(UserAccountId AccountId, Guid InvitationId,
    string Type, RequestMetadata Metadata) : IRequest;
