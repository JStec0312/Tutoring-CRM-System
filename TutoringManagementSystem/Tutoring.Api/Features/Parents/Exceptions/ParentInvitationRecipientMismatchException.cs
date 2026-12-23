using Tutoring.Api.Features.Common.Exceptions;

namespace Tutoring.Api.Features.Parents.Exceptions;

public sealed class ParentInvitationRecipientMismatchException() : ForbiddenException("ParentInvitations.RecipientMismatch", "This invitation belongs to another email address.");
