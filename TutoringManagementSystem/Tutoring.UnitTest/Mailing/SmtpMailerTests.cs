using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using MimeKit;
using Tutoring.Infrastructure.Mailing;

namespace Tutoring.UnitTest.Mailing;

public sealed class SmtpMailerTests
{
    [Fact]
    public async Task AnonymousLocalSmtp_ShouldSendMessageWithoutAuthentication()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverTask = ReceiveMessageAsync(listener, cancellation.Token);
        var mailer = new SmtpMailer(Options.Create(new SmtpOptions
        {
            Host = "127.0.0.1",
            Port = port,
            FromEmail = "sender@example.com",
            FromName = "Tutoring CRM"
        }));

        await mailer.SendAsync(
            "recipient@example.com", "Test subject", "<p>Test body</p>", cancellation.Token);

        var messageText = await serverTask;
        using var messageStream = new MemoryStream(Encoding.UTF8.GetBytes(messageText));
        using var message = MimeMessage.Load(messageStream);
        Assert.Equal("sender@example.com", Assert.Single(message.From.Mailboxes).Address);
        Assert.Equal("recipient@example.com", Assert.Single(message.To.Mailboxes).Address);
        Assert.Equal("Test subject", message.Subject);
        Assert.Contains("Test body", message.HtmlBody);
    }

    [Fact]
    public async Task RequiredStartTls_WhenServerDoesNotSupportIt_ShouldRejectBeforeSendingCredentials()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverTask = ServeWithoutStartTlsAsync(listener, cancellation.Token);
        var mailer = new SmtpMailer(Options.Create(new SmtpOptions
        {
            Host = "127.0.0.1",
            Port = port,
            UseStartTls = true,
            UserName = "resend",
            Password = "test-api-key",
            FromEmail = "sender@example.com"
        }));

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            mailer.SendAsync("recipient@example.com", "Test", "<p>Test</p>", cancellation.Token));

        // The client must close the connection without sending AUTH or message data.
        Assert.Null(await serverTask);
    }

    private static async Task<string?> ServeWithoutStartTlsAsync(
        TcpListener listener, CancellationToken cancellationToken)
    {
        using var connection = await listener.AcceptTcpClientAsync(cancellationToken);
        await using var stream = connection.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        await using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\r\n"
        };

        await writer.WriteLineAsync("220 localhost SMTP test server".AsMemory(), cancellationToken);
        var greeting = await reader.ReadLineAsync(cancellationToken);
        Assert.NotNull(greeting);
        Assert.StartsWith("EHLO ", greeting);
        await writer.WriteLineAsync("250-localhost".AsMemory(), cancellationToken);
        await writer.WriteLineAsync("250 AUTH PLAIN".AsMemory(), cancellationToken);

        return await reader.ReadLineAsync(cancellationToken);
    }

    private static async Task<string> ReceiveMessageAsync(
        TcpListener listener, CancellationToken cancellationToken)
    {
        using var connection = await listener.AcceptTcpClientAsync(cancellationToken);
        await using var stream = connection.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\r\n"
        };
        var message = new StringBuilder();
        await writer.WriteLineAsync("220 localhost SMTP test server".AsMemory(), cancellationToken);

        while (true)
        {
            var command = await reader.ReadLineAsync(cancellationToken);
            Assert.NotNull(command);
            if (command.StartsWith("EHLO ", StringComparison.Ordinal) ||
                command.StartsWith("MAIL FROM:", StringComparison.Ordinal) ||
                command.StartsWith("RCPT TO:", StringComparison.Ordinal))
            {
                await writer.WriteLineAsync("250 OK".AsMemory(), cancellationToken);
            }
            else if (command == "DATA")
            {
                await writer.WriteLineAsync("354 Send message".AsMemory(), cancellationToken);
                while (true)
                {
                    var line = await reader.ReadLineAsync(cancellationToken);
                    Assert.NotNull(line);
                    if (line == ".")
                    {
                        break;
                    }

                    message.Append(line).Append("\r\n");
                }

                await writer.WriteLineAsync("250 Accepted".AsMemory(), cancellationToken);
            }
            else if (command == "QUIT")
            {
                await writer.WriteLineAsync("221 Goodbye".AsMemory(), cancellationToken);
                return message.ToString();
            }
            else
            {
                throw new InvalidOperationException("Unexpected SMTP command: " + command);
            }
        }
    }
}
