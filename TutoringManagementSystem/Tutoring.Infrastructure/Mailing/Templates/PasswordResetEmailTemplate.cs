namespace Tutoring.Infrastructure.Mailing.Templates;

public static class PasswordResetEmailTemplate
{
    public const string Subject =
        "Reset your Tutoring CRM password";

    public static string Render(
        string resetUrl)
    {
        return $$"""
        <html>
        <body>
            <p>Hello,</p>

            <p>
                We received a request to reset your password.
            </p>

            <p>
                <a href="{{resetUrl}}">
                    Reset password
                </a>
            </p>

            <p>
                If you did not request a password reset,
                you can ignore this email.
            </p>
        </body>
        </html>
        """;
    }
}