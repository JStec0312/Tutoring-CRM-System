using System.Text.Encodings.Web;

namespace Tutoring.Infrastructure.Mailing.Templates;

public static class ParentalConsentRequestedEmailTemplate
{
    public const string Subject = "Tutoring CRM: parental consent requested";

    public static string Render(string studentEmail, string confirmationUrl)
    {
        return $"""
            <!DOCTYPE html><html lang="en"><body>
            <h1>Parental consent requested</h1>
            <p>A student using {HtmlEncoder.Default.Encode(studentEmail)} has requested a Tutoring CRM account
            and provided your email as their parent or legal guardian.</p>
            <p>Review the information and explicitly accept or decline on the next page.
            Opening this link does not grant consent. The link expires in 24 hours.</p>
            <p><a href="{HtmlEncoder.Default.Encode(confirmationUrl)}">Review the consent request</a></p>
            <p>If you do not recognise this request, you can decline it or ignore this email.</p>
            </body></html>
            """;
    }
}
