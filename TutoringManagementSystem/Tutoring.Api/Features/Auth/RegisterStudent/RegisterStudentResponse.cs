namespace Tutoring.Api.Features.Auth.RegisterStudent;

public sealed record RegisterStudentResponse(
    Guid UserId,
    bool ParentalConsentRequired = false
    );
