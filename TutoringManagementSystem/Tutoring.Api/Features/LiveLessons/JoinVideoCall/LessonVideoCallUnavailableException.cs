using Tutoring.Api.Features.Common.Exceptions;

namespace Tutoring.Api.Features.LiveLessons.JoinVideoCall;


public sealed class LessonVideoCallUnavailableException()
    : ConflictException(
        "Lessons.VideoCallUnavailable",
        "Video call is not available for this lesson.")
{
}