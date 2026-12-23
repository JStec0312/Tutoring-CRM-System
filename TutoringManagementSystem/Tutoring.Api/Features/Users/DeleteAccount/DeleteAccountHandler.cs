using System.Data;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Common.Authorization;
using Tutoring.Api.Features.Common.Exceptions;
using Tutoring.Domain.Identity;
using Tutoring.Domain.LearningMaterials;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.FileStorage;
using Tutoring.Infrastructure.Mailing;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Persistence;
using Tutoring.Api.Features.LiveLessons.Whiteboard;
using Tutoring.Infrastructure.LiveKit;

namespace Tutoring.Api.Features.Users.DeleteAccount;

public sealed class DeleteAccountHandler(
    TutoringDbContext db,
    TimeProvider clock,
    WhiteboardConnections whiteboardConnections,
    ILiveKitParticipantRemover videoParticipantRemover,
    ILogger<DeleteAccountHandler> logger) : IRequestHandler<DeleteAccountCommand, DeleteAccountResponse>
{
    public async Task<DeleteAccountResponse> Handle(DeleteAccountCommand request, CancellationToken cancellationToken)
    {
        if (!request.ConfirmDeletion)
        {
            throw new AccountDeletionNotConfirmedException();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var account = await db.UserAccounts.SingleOrDefaultAsync(user => user.Id == request.AccountId, cancellationToken);
        if (account is null || !account.IsActive)
        {
            throw new AuthException("Users.AccountInactive", "The account is no longer active.");
        }

        var now = clock.GetUtcNow();
        var email = account.Email.Value;
        await RemoveAuthenticationDataAsync(request.AccountId, email, cancellationToken);

        var students = await db.Students.Where(student => student.UserAccountId == request.AccountId).ToListAsync(cancellationToken);
        foreach (var student in students)
        {
            student.Anonymize();
        }

        var tutors = await db.Tutors.Where(tutor => tutor.UserAccountId == request.AccountId).ToListAsync(cancellationToken);
        foreach (var tutor in tutors)
        {
            tutor.Deactivate();
        }

        var agreements = await db.TutoringAgreements.ForParticipant(request.AccountId)
            .Include(agreement => agreement.Tutor).ToListAsync(cancellationToken);
        foreach (var agreement in agreements)
        {
            agreement.End(agreement.Tutor.UserAccountId == request.AccountId);
        }

        var lessons = await db.Lessons.ForParticipant(request.AccountId)
            .Where(lesson => lesson.Status == LessonStatus.Scheduled && lesson.TimeSlot.StartsAtUtc >= now)
            .ToListAsync(cancellationToken);
        foreach (var lesson in lessons)
        {
            var party = LessonCancellationParty.Student;
            if (lesson.Agreement.Tutor.UserAccountId == request.AccountId)
            {
                party = LessonCancellationParty.Tutor;
            }
            lesson.Cancel(party, new CancellationReason("Account deleted"), request.AccountId, now);
        }

        await RemoveInvitationsAndEmailsAsync(request.AccountId, email, cancellationToken);
        await QueueFileCleanupAsync(request.AccountId, now, cancellationToken);
        var videoDisconnect = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Type = AccountVideoDisconnect.MessageType,
            Payload = request.AccountId.Value.ToString("D"),
            OccurredAtUtc = now
        };
        db.OutboxMessages.Add(videoDisconnect);
        account.Delete();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        whiteboardConnections.Disconnect(request.AccountId.Value);
        // Account deletion is committed. A disconnected HTTP client must not cancel cleanup.
        using var disconnectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await videoParticipantRemover.RemoveAccountAsync(request.AccountId, disconnectTimeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Video disconnect queued for retry. UserId: {UserId}, ExceptionType: {ExceptionType}",
                request.AccountId.Value, exception.GetType().Name);
        }

        logger.LogInformation("Account anonymized and closed. UserId: {UserId}", request.AccountId.Value);
        return new DeleteAccountResponse("Deleted");
    }

    private async Task RemoveAuthenticationDataAsync(UserAccountId accountId, string email, CancellationToken cancellationToken)
    {
        await db.RefreshTokens.Where(token => token.UserAccountId == accountId).ExecuteDeleteAsync(cancellationToken);
        await db.PasswordResetTokens.Where(token => token.UserAccountId == accountId).ExecuteDeleteAsync(cancellationToken);
        await db.EmailVerificationTokens.Where(token => token.UserAccountId == accountId).ExecuteDeleteAsync(cancellationToken);
        await db.GoogleSignInContinuations.Where(token => token.AccountId == accountId || token.Email == email)
            .ExecuteDeleteAsync(cancellationToken);
        await db.GoogleSignInAccountLinks.Where(link => link.AccountId == accountId).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task RemoveInvitationsAndEmailsAsync(UserAccountId accountId, string email, CancellationToken cancellationToken)
    {
        var invitations = await db.StudentInvitations
            .Where(invitation => invitation.Tutor.UserAccountId == accountId || invitation.Recipient.Value == email)
            .ToListAsync(cancellationToken);
        var invitationIds = invitations.Select(invitation => invitation.Id.Value).ToHashSet();
        db.StudentInvitations.RemoveRange(invitations);

        var parentInvitations = await db.ParentInvitations
            .Where(x => x.ParentAccountId == accountId || x.Recipient.Value == email).ToListAsync(cancellationToken);
        invitationIds.UnionWith(parentInvitations.Select(x => x.Id.Value));
        db.ParentInvitations.RemoveRange(parentInvitations);
        await db.ParentStudentLinks.Where(x => x.ParentAccountId == accountId || x.Student.UserAccountId == accountId)
            .ExecuteDeleteAsync(cancellationToken);

        var messages = await db.OutboxMessages.Where(message =>
                message.Type == UserRegisteredIntegrationEvent.EventType ||
                message.Type == PasswordResetRequestedIntegrationEvent.EventType ||
                message.Type == StudentInvitationCreatedIntegrationEvent.EventType ||
                message.Type == ParentInvitationCreatedIntegrationEvent.EventType)
            .ToListAsync(cancellationToken);
        foreach (var message in messages)
        {
            using var document = JsonDocument.Parse(message.Payload);
            var payload = document.RootElement;
            var belongsToAccount = payload.TryGetProperty("UserId", out var userId) && userId.GetGuid() == accountId.Value;
            var matchesEmail = payload.TryGetProperty("Email", out var recipient) &&
                string.Equals(recipient.GetString(), email, StringComparison.OrdinalIgnoreCase);
            var matchesInvitation = payload.TryGetProperty("InvitationId", out var invitationId) &&
                invitationIds.Contains(invitationId.GetGuid());
            if (belongsToAccount || matchesEmail || matchesInvitation)
            {
                db.OutboxMessages.Remove(message);
            }
        }
    }

    private async Task QueueFileCleanupAsync(UserAccountId accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var materials = await db.LearningMaterials
            .Where(material => material.UploadedByUserAccountId == accountId && material.Status != MaterialStatus.Deleted)
            .ToListAsync(cancellationToken);
        foreach (var material in materials)
        {
            material.Delete();
            db.OutboxMessages.Add(new OutboxMessage
            {
                Id = Guid.NewGuid(),
                Type = LearningMaterialCleanup.MessageType,
                Payload = material.Id.Value.ToString("D"),
                OccurredAtUtc = now
            });
        }
    }
}
