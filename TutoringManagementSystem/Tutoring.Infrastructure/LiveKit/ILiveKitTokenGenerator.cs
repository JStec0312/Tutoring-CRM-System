using Tutoring.Domain.Identity;

namespace Tutoring.Infrastructure.LiveKit;

public interface ILiveKitTokenGenerator
{
    string Generate(
        UserAccountId userId,
        string userName,
        string roomName,
        DateTimeOffset expiresAtUtc);
}