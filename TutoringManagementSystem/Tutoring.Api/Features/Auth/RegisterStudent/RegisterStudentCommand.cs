using MediatR;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.RegisterStudent;

public sealed record RegisterStudentCommand(
    string Email,
    string Password,
    string UserName,
    RequestMetadata Metadata,
    bool? Is16OrOlder = null,
    string? ParentEmail = null
) : IRequest<RegisterStudentResponse>;
