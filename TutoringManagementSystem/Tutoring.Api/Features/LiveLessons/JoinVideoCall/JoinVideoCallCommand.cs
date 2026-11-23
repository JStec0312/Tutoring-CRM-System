using MediatR;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Api.Features.LiveLessons.JoinVideoCall;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.JoinVideoCall;

public sealed record JoinVideoCallCommand(
    UserAccountId UserAccountId,
    Guid LessonId,
    RequestMetadata RequestMetadata
) : IRequest<JoinVideoCallResponse>;