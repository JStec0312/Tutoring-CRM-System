using MediatR;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

public sealed record SaveLessonWhiteboardCommand(
    UserAccountId AccountId,
    Guid LessonId,
    string? SceneJson,
    long? ExpectedVersion,
    RequestMetadata RequestMetadata)
    : IRequest<SaveLessonWhiteboardResponse>;
