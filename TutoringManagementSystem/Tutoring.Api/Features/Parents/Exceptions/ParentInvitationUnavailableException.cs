using Tutoring.Api.Features.Common.Exceptions;

namespace Tutoring.Api.Features.Parents.Exceptions;

public sealed class ParentInvitationUnavailableException() : ConflictException("ParentInvitations.Unavailable", "This invitation has expired or has already been used.");
