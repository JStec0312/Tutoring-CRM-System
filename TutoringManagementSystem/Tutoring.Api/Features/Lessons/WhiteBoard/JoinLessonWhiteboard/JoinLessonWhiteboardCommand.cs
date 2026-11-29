using MediatR;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.LiveLessons.WhiteBoard.JoinLessonWhiteboard;

public sealed record JoinLessonWhiteboardCommand(
    UserAccountId AccountId,
    Guid LessonId,
    string ConnectionId,
    RequestMetadata RequestMetadata)
    : IRequest<JoinLessonWhiteboardResponse>;