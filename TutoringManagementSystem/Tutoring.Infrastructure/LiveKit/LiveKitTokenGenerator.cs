namespace Tutoring.Infrastructure.LiveKit;

using LiveKitSdk = Livekit.Server.Sdk.Dotnet;   

using Microsoft.Extensions.Options;
using Tutoring.Domain.Identity;

public class LiveKitTokenGenerator(
    IOptions<LiveKitOptions> options
) : ILiveKitTokenGenerator
{
    public string Generate(UserAccountId userId, string userName, string roomName, DateTimeOffset expiresAtUtc)
    {
        var settings = options.Value;
        var videoGrant = new LiveKitSdk.VideoGrants{
            RoomJoin = true,
            Room = roomName,
            CanPublish = true,
            CanSubscribe = true,    
            CanPublishData = true
        }; 
        return new LiveKitSdk.AccessToken(
            settings.ApiKey,
            settings.ApiSecret)
            .WithIdentity(userId.Value.ToString())
            .WithName(userName)
            .WithExpiration(expiresAtUtc)
            .WithGrants(videoGrant)
            .ToJwt();
    }
}