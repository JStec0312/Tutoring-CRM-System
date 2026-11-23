using Tutoring.Domain.Identity;

namespace Tutoring.Infrastructure.LiveKit;

public interface ILiveKitTokenGenerator
{
    string Generate(
        UserAccountId userId,
        string roomName,
        DateTimeOffset expiresAtUtc);
}