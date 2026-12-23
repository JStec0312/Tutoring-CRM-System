using System.ComponentModel.DataAnnotations;

namespace Tutoring.Api.Features.Students.AcceptReceivedInvitation;

public sealed record AcceptReceivedInvitationRequest([Required, RegularExpression("^(Tutor|Parent)$")] string Type);
