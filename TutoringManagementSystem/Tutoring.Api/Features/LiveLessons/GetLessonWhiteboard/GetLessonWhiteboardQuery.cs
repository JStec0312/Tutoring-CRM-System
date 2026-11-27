using MediatR;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.GetLessonWhiteboard;

public sealed record GetLessonWhiteboardQuery(
    UserAccountId AccountId,
    Guid LessonId,
    RequestMetadata RequestMetadata)
    : IRequest<GetLessonWhiteboardResponse>;
