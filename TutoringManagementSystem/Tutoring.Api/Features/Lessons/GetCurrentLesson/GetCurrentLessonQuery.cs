using MediatR;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Lessons.GetCurrentLesson;

public sealed record GetCurrentLessonQuery(UserAccountId AccountId, bool TutorOnly, RequestMetadata RequestMetadata)
    : IRequest<CurrentLessonResponse>;
