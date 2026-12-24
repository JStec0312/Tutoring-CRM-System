using System.Security.Cryptography;
using System.Text;
using Tutoring.Domain.Identity;

namespace Tutoring.Infrastructure.Authentication.ParentalConsent;

public sealed class ParentalConsentRequest
{
    private ParentalConsentRequest() { }

    public UserAccountId UserAccountId { get; private set; }
    public string DecisionTokenHash { get; private set; } = null!;
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? UsedAtUtc { get; private set; }

    public ParentalConsentRequest(UserAccountId accountId, string decisionToken, DateTimeOffset now)
    {
        UserAccountId = accountId;
        DecisionTokenHash = HashToken(decisionToken);
        ExpiresAtUtc = now.AddHours(24);
    }

    public void EnsureUsable(DateTimeOffset now)
    {
        if (UsedAtUtc is not null || ExpiresAtUtc <= now)
        {
            throw new ArgumentException("The consent link is invalid, expired or has already been used.");
        }
    }

    public static string GenerateToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public static string HashToken(string token)
    {
        if (token is not { Length: 64 } || !token.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("The consent link is invalid or expired.");
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
