using MediatR;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.RegisterParent;

public sealed record RegisterParentCommand(
    string Email,
    string Password,
    string UserName,
    RequestMetadata Metadata
) : IRequest<RegisterParentResponse>;
