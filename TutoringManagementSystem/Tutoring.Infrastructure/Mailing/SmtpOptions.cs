using System.Net.Mail;

namespace Tutoring.Infrastructure.Mailing;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; init; } = "localhost";
    public int Port { get; init; } = 1025;
    public bool UseStartTls { get; init; }
    public string UserName { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;

    public string FromEmail { get; init; } = "noreply@tutoring.local";
    public string FromName { get; init; } = "Tutoring CRM";

    public static bool IsValid(SmtpOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Host) || options.Port < 1 || options.Port > 65535)
        {
            return false;
        }

        if (!MailAddress.TryCreate(options.FromEmail, out _))
        {
            return false;
        }

        var hasUserName = !string.IsNullOrWhiteSpace(options.UserName);
        var hasPassword = !string.IsNullOrEmpty(options.Password);
        if (hasUserName != hasPassword)
        {
            return false;
        }

        if (hasUserName && !options.UseStartTls)
        {
            return false;
        }

        return true;
    }
}
