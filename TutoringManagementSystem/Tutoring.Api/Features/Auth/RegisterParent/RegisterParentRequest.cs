namespace Tutoring.Api.Features.Auth.RegisterParent;

public sealed record RegisterParentRequest(
    string Email,
    string Password,
    string UserName
);
