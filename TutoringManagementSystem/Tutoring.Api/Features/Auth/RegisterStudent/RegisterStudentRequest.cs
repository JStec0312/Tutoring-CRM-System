namespace Tutoring.Api.Features.Auth.RegisterStudent;

public sealed record RegisterStudentRequest(
    string Email,
    string Password,
    string UserName,
    bool? Is16OrOlder = null,
    string? ParentEmail = null
);
