using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.GetVideoCallPresence;

public sealed record GetVideoCallPresenceQuery(UserAccountId AccountId, Guid LessonId)
    : IRequest<GetVideoCallPresenceResponse>;
