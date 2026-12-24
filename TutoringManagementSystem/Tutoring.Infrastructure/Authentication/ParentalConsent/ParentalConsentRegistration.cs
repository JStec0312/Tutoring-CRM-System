using System.Text.Json;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.Mailing;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Infrastructure.Authentication.ParentalConsent;

public static class ParentalConsentRegistration
{
    public static void Create(TutoringDbContext db, UserAccount account, DateTimeOffset now)
    {
        if (account.Is16OrOlder != false)
        {
            return;
        }
        var decisionToken = ParentalConsentRequest.GenerateToken();
        db.ParentalConsentRequests.Add(new ParentalConsentRequest(account.Id, decisionToken, now));
        QueueEmail(db, account, decisionToken, now);
    }

    private static void QueueEmail(TutoringDbContext db, UserAccount account, string token, DateTimeOffset now)
    {
        var message = new ParentalConsentRequestedEvent(account.ParentEmail!, account.Email.Value, token);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Type = ParentalConsentRequestedEvent.EventType,
            Payload = JsonSerializer.Serialize(message),
            OccurredAtUtc = now,
            RetryCount = 0
        });
    }
}
