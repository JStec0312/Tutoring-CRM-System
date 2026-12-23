using Tutoring.Infrastructure.Mailing.Handlers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Infrastructure.Mailing;

public sealed class EmailEventDispatcher
{
    private readonly IReadOnlyDictionary<string, IEmailEventHandler> _handlers;
    private readonly IServiceScopeFactory _scopeFactory;

    public IReadOnlyCollection<string> SupportedEventTypes { get; }

    public EmailEventDispatcher(
        IEnumerable<IEmailEventHandler> handlers,
        IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
        var handlerArray = handlers.ToArray();

        _handlers = handlerArray.ToDictionary(
            handler => handler.EventType,
            StringComparer.Ordinal);

        SupportedEventTypes = handlerArray
            .Select(handler => handler.EventType)
            .ToArray();
    }

    public async Task DispatchAsync(
        string eventType,
        string payload,
        CancellationToken cancellationToken)
    {
        if (!_handlers.TryGetValue(eventType, out var handler))
        {
            throw new InvalidOperationException(
                $"No email handler registered for event type '{eventType}'.");
        }

        // Messages already published to RabbitMQ can outlive account deletion.
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TutoringDbContext>();
        if (eventType == UserRegisteredIntegrationEvent.EventType ||
            eventType == PasswordResetRequestedIntegrationEvent.EventType)
        {
            using var document = JsonDocument.Parse(payload);
            var accountId = new UserAccountId(document.RootElement.GetProperty("UserId").GetGuid());
            if (!await db.UserAccounts.AnyAsync(account => account.Id == accountId &&
                    account.Status != AccountStatus.Deleted, cancellationToken))
            {
                return;
            }
        }
        else if (eventType == StudentInvitationCreatedIntegrationEvent.EventType)
        {
            using var document = JsonDocument.Parse(payload);
            var invitationId = new Tutoring.Domain.StudentInvitations.StudentInvitationId(
                document.RootElement.GetProperty("InvitationId").GetGuid());
            if (!await db.StudentInvitations.AnyAsync(invitation => invitation.Id == invitationId, cancellationToken))
            {
                return;
            }
        }

        if (eventType == ParentInvitationCreatedIntegrationEvent.EventType)
        {
            using var document = JsonDocument.Parse(payload);
            var invitationId = new Tutoring.Domain.Parents.ParentInvitationId(document.RootElement.GetProperty("InvitationId").GetGuid());
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            if (!await db.ParentInvitations.AnyAsync(x => x.Id == invitationId &&
                    x.ParentAccount.Status == AccountStatus.Active && x.ValidUntilUtc > now &&
                    (x.Status == Tutoring.Domain.StudentInvitations.InvitationStatus.Created ||
                     x.Status == Tutoring.Domain.StudentInvitations.InvitationStatus.Sent), cancellationToken))
                return;
        }

        await handler.HandleAsync(
            payload,
            cancellationToken);
    }
}
