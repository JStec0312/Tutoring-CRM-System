using System.Text.Json;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure.Authentication.ParentalConsent;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Mailing.Templates;

namespace Tutoring.Infrastructure.Mailing.Handlers;

public sealed class ParentalConsentRequestedEmailHandler(IMailer mailer, IOptions<ParentalConsentOptions> options)
    : IEmailEventHandler
{
    public string EventType => ParentalConsentRequestedEvent.EventType;

    public async Task HandleAsync(string payload, CancellationToken cancellationToken)
    {
        var message = JsonSerializer.Deserialize<ParentalConsentRequestedEvent>(payload)
            ?? throw new JsonException("Invalid parental consent event.");
        var url = options.Value.ConfirmationUrl + "?token=" + Uri.EscapeDataString(message.Token);
        await mailer.SendAsync(message.ParentEmail, ParentalConsentRequestedEmailTemplate.Subject,
            ParentalConsentRequestedEmailTemplate.Render(message.StudentEmail, url), cancellationToken);
    }
}
