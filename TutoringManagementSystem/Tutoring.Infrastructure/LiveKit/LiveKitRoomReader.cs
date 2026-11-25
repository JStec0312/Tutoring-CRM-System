using Microsoft.Extensions.Options;
using LiveKitSdk = Livekit.Server.Sdk.Dotnet;

namespace Tutoring.Infrastructure.LiveKit;

public sealed class LiveKitRoomReader(HttpClient httpClient, IOptions<LiveKitOptions> options) : ILiveKitRoomReader
{
    public async Task<IReadOnlyList<string>> GetActiveParticipantIdentitiesAsync(
        string roomName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var settings = options.Value;
            var serverUrl = settings.InternalUrl;
            if (string.IsNullOrWhiteSpace(serverUrl)) serverUrl = settings.PublicUrl;
            var endpoint = new UriBuilder(serverUrl);
            if (endpoint.Scheme == "ws") endpoint.Scheme = "http";
            else if (endpoint.Scheme == "wss") endpoint.Scheme = "https";

            var client = new LiveKitSdk.RoomServiceClient(endpoint.Uri.ToString(), settings.ApiKey, settings.ApiSecret, httpClient);
            var response = await client.ListParticipants(new LiveKitSdk.ListParticipantsRequest { Room = roomName })
                .WaitAsync(cancellationToken);
            return response.Participants
                .Where(participant => participant.State == LiveKitSdk.ParticipantInfo.Types.State.Active)
                .Select(participant => participant.Identity)
                .ToArray();
        }
        catch (LiveKitSdk.TwirpException exception) when (exception.Status == 404)
        {
            return [];
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or LiveKitSdk.TwirpException
            or OperationCanceledException or ArgumentException or UriFormatException)
        {
            throw new LiveKitUnavailableException(exception);
        }
    }
}
