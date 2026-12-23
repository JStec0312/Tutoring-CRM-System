using Tutoring.Api.Features.Common.Exceptions;

namespace Tutoring.Api.Features.Parents.Exceptions;

public sealed class ParentInvitationNotFoundException() : NotFoundException("ParentInvitations.NotFound", "This invitation link is invalid.");
