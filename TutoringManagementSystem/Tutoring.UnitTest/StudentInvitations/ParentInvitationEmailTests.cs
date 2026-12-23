using System.Text.Json;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure.Mailing;
using Tutoring.Infrastructure.Mailing.Handlers;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.StudentInvitations;

namespace Tutoring.UnitTest.StudentInvitations;

public sealed class ParentInvitationEmailTests
{
    [Fact]
    public async Task Handle_UsesParentInvitationRouteAndEscapesHtml()
    {
        var mailer = new RecordingMailer();
        var handler = new ParentInvitationCreatedEmailHandler(mailer,
            Options.Create(new StudentInvitationOptions { FrontendBaseUrl = "https://example.com/" }));
        var message = new ParentInvitationCreatedIntegrationEvent(Guid.NewGuid(), "student@example.com",
            "invitation-token", "<script>alert(1)</script>", DateTimeOffset.Parse("2027-01-01T10:00:00Z"));

        await handler.HandleAsync(JsonSerializer.Serialize(message), CancellationToken.None);

        Assert.Equal(ParentInvitationCreatedIntegrationEvent.EventType, handler.EventType);
        Assert.Equal("student@example.com", mailer.Recipient);
        Assert.Equal("Parent connection invitation", mailer.Subject);
        Assert.Contains("https://example.com/parent-invitations/invitation-token", mailer.Html);
        Assert.Contains("&lt;script&gt;", mailer.Html);
        Assert.DoesNotContain("<script>", mailer.Html);
        Assert.Contains("2027-01-01 10:00 UTC", mailer.Html);
    }

    private sealed class RecordingMailer : IMailer
    {
        public string Recipient { get; private set; } = "";
        public string Subject { get; private set; } = "";
        public string Html { get; private set; } = "";
        public Task SendAsync(string recipient, string subject, string htmlBody, CancellationToken cancellationToken)
        {
            Recipient = recipient;
            Subject = subject;
            Html = htmlBody;
            return Task.CompletedTask;
        }
    }
}
