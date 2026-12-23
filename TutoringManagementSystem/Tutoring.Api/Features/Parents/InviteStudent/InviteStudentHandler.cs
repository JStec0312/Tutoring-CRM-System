using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tutoring.Api.Features.Parents.Exceptions;
using Tutoring.Api.Features.Students.Exceptions;
using Tutoring.Domain.Common;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Parents;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Domain.Students;
using Tutoring.Infrastructure.Mailing;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Persistence;
using Tutoring.Infrastructure.StudentInvitations;

namespace Tutoring.Api.Features.Parents.InviteStudent;

public sealed class InviteStudentHandler(TutoringDbContext db, IStudentInvitationTokenGenerator tokenGenerator,
    IOptions<StudentInvitationOptions> options, TimeProvider timeProvider)
    : IRequestHandler<InviteStudentCommand, InviteStudentResponse>
{
    public async Task<InviteStudentResponse> Handle(InviteStudentCommand request, CancellationToken cancellationToken)
    {
        var recipient = new EmailAddress(request.Email);
        var student = await db.Students.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Status == StudentStatus.Active && x.Account != null && x.Account.Status == AccountStatus.Active &&
            x.Account.Email.Value == recipient.Value, cancellationToken);
        if (student is null)
        {
            throw StudentNotFoundException.ForRecipientEmail();
        }
        var parent = await db.UserAccounts.AsNoTracking().SingleAsync(x => x.Id == request.ParentAccountId, cancellationToken);
        if (await db.ParentStudentLinks.AnyAsync(x => x.ParentAccountId == request.ParentAccountId && x.StudentId == student.Id, cancellationToken))
        {
            throw new ParentStudentAlreadyLinkedException();
        }

        var now = timeProvider.GetUtcNow();
        var previous = await db.ParentInvitations.Where(x => x.ParentAccountId == request.ParentAccountId &&
            x.Recipient.Value == recipient.Value && (x.Status == InvitationStatus.Created || x.Status == InvitationStatus.Sent))
            .ToListAsync(cancellationToken);
        foreach (var invitation in previous)
        {
            invitation.Expire();
        }
        var token = tokenGenerator.Generate();
        var created = new ParentInvitation(parent.Id, recipient, token.tokenHash, now.AddDays(options.Value.ValidDays), now);
        db.ParentInvitations.Add(created);
        var message = new ParentInvitationCreatedIntegrationEvent(created.Id.Value, recipient.Value,
            token.rawToken, parent.Profile.UserName, created.ValidUntilUtc);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.NewGuid(), Type = ParentInvitationCreatedIntegrationEvent.EventType,
            Payload = JsonSerializer.Serialize(message), OccurredAtUtc = now, RetryCount = 0
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ParentInvitationUnavailableException();
        }
        var url = options.Value.FrontendBaseUrl.TrimEnd('/') + "/parent-invitations/" + Uri.EscapeDataString(token.rawToken);
        return new InviteStudentResponse(created.Id.Value, url, created.ValidUntilUtc);
    }
}
