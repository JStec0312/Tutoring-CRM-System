using Microsoft.Extensions.Options;
using Tutoring.Domain.Identity;
using LiveKitSdk = Livekit.Server.Sdk.Dotnet;

namespace Tutoring.Infrastructure.LiveKit;

public sealed class LiveKitParticipantRemover(HttpClient httpClient, IOptions<LiveKitOptions> options)
    : ILiveKitParticipantRemover
{
    public async Task RemoveAccountAsync(UserAccountId accountId, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var serverUrl = settings.InternalUrl;
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            serverUrl = settings.PublicUrl;
        }
        var endpoint = new UriBuilder(serverUrl);
        if (endpoint.Scheme == "ws")
        {
            endpoint.Scheme = "http";
        }
        else if (endpoint.Scheme == "wss")
        {
            endpoint.Scheme = "https";
        }

        var client = new LiveKitSdk.RoomServiceClient(
            endpoint.Uri.ToString(), settings.ApiKey, settings.ApiSecret, httpClient);
        var rooms = await client.ListRooms(new LiveKitSdk.ListRoomsRequest()).WaitAsync(cancellationToken);
        foreach (var room in rooms.Rooms)
        {
            // Include rooms for completed lessons too: an old call may still be connected.
            if (!room.Name.StartsWith("lesson-", StringComparison.Ordinal))
            {
                continue;
            }
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await client.RemoveParticipant(new LiveKitSdk.RoomParticipantIdentity
                {
                    Room = room.Name,
                    Identity = accountId.Value.ToString("D")
                }).WaitAsync(cancellationToken);
            }
            catch (LiveKitSdk.TwirpException exception) when (exception.Status == 404)
            {
                // Removing an absent participant/room is a successful, repeatable cleanup.
            }
        }
    }
}
