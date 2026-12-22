using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Api.Features.Common.Http;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Calendar.GetCalendarLessons;

[ApiController]
[Authorize(Roles = nameof(UserRole.Tutor) + "," + nameof(UserRole.Student))]
[Route("api/calendar")]
public sealed class GetCalendarLessonsController(
    ISender sender)
    : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyCollection<CalendarLessonResponse>>>
        GetCalendarLessons(
            [FromQuery] GetCalendarLessonsRequest request,
            CancellationToken cancellationToken)
    {
        var subject = User.FindFirst("sub")?.Value;

        var metadata = new RequestMetadata(
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent: Request.Headers.UserAgent.ToString(),
            TraceId: HttpContext.TraceIdentifier);

        if (!Guid.TryParse(subject, out var userAccountId))
        {
            return Unauthorized();
        }

        if (request.From >= request.To)
        {
            return BadRequest();
        }

        if ((request.TutorOnly || request.AwaitingOutcome) && !User.IsInRole(nameof(UserRole.Tutor)))
            return Forbid();

        var lessons = await sender.Send(
            new GetCalendarLessonsQuery(
                new UserAccountId(userAccountId),
                request.From.ToUniversalTime(),
                request.To.ToUniversalTime(),
                metadata,
                request.TutorOnly || request.AwaitingOutcome,
                request.AwaitingOutcome,
                request.AgreementId),
            cancellationToken);

        return Ok(lessons);
    }
}
