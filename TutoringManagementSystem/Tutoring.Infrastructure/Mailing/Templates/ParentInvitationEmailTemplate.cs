using System.Text.Encodings.Web;

namespace Tutoring.Infrastructure.Mailing.Templates;

public static class ParentInvitationEmailTemplate
{
    public const string Subject = "Parent connection invitation";

    public static string Render(string parentName, string url, DateTimeOffset validUntilUtc)
    {
        var name = HtmlEncoder.Default.Encode(parentName);
        var encodedUrl = HtmlEncoder.Default.Encode(url);
        return $"""
            <h1>Parent connection invitation</h1>
            <p>{name} wants to connect with your student account in Tutoring CRM.</p>
            <p>Accept only if you recognize this parent. This connection will allow access to your lessons, materials and payments when those views become available.</p>
            <p><a href="{encodedUrl}">Open invitation</a></p>
            <p>Valid until {validUntilUtc:yyyy-MM-dd HH:mm} UTC.</p>
            """;
    }
}
