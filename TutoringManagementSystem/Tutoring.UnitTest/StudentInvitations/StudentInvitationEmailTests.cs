using System.Text.Json;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure.Mailing;
using Tutoring.Infrastructure.Mailing.Handlers;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.StudentInvitations;

namespace Tutoring.UnitTest.StudentInvitations;

public sealed class StudentInvitationEmailTests
{
    [Theory]
    [InlineData("https://web.example.com")]
    [InlineData("https://web.example.com/")]
    public async Task InvitationEmail_LinksToConfiguredFrontendPage(string frontendBaseUrl)
    {
        var mailer = new RecordingMailer();
        var handler = new StudentInvitationCreatedEmailHandler(mailer,
            Options.Create(new StudentInvitationOptions { FrontendBaseUrl = frontendBaseUrl }));
        var invitation = new StudentInvitationCreatedIntegrationEvent(
            Guid.NewGuid(), "student@example.com", "invitation-token", "Math lessons",
            "Mathematics", DateTimeOffset.UtcNow.AddDays(7));

        await handler.HandleAsync(JsonSerializer.Serialize(invitation), CancellationToken.None);

        Assert.Equal("student@example.com", mailer.Recipient);
        Assert.Contains("href=\"https://web.example.com/invitations/invitation-token\"", mailer.HtmlBody);
        Assert.DoesNotContain("/api/", mailer.HtmlBody);
    }

    private sealed class RecordingMailer : IMailer
    {
        public string Recipient { get; private set; } = "";
        public string HtmlBody { get; private set; } = "";

        public Task SendAsync(string recipient, string subject, string htmlBody, CancellationToken cancellationToken)
        {
            Recipient = recipient;
            HtmlBody = htmlBody;
            return Task.CompletedTask;
        }
    }
}
