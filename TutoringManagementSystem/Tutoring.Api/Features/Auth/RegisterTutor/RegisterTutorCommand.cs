using MediatR;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.Api.Features.Auth.RegisterTutor;

public sealed record RegisterTutorCommand(
    string Email,
    string Password,
    string UserName,
    RequestMetadata Metadata
) : IRequest<RegisterTutorResponse>;
