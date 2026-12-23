using System.Text.Json;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Mailing.Templates;
using Tutoring.Infrastructure.StudentInvitations;
namespace Tutoring.Infrastructure.Mailing.Handlers;

public sealed class ParentInvitationCreatedEmailHandler(IMailer mailer, IOptions<StudentInvitationOptions> options) : IEmailEventHandler
{
    public string EventType => ParentInvitationCreatedIntegrationEvent.EventType;
    public async Task HandleAsync(string payload, CancellationToken cancellationToken)
    {
        var message = JsonSerializer.Deserialize<ParentInvitationCreatedIntegrationEvent>(payload)
            ?? throw new JsonException("Invalid parent invitation event.");
        var url = options.Value.FrontendBaseUrl.TrimEnd('/') + "/parent-invitations/" + Uri.EscapeDataString(message.InvitationToken);
        await mailer.SendAsync(message.Email, ParentInvitationEmailTemplate.Subject,
            ParentInvitationEmailTemplate.Render(message.ParentName, url, message.ValidUntilUtc), cancellationToken);
    }
}
