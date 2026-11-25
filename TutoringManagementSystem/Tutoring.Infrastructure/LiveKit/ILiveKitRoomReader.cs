namespace Tutoring.Infrastructure.LiveKit;

public interface ILiveKitRoomReader
{
    Task<IReadOnlyList<string>> GetActiveParticipantIdentitiesAsync(string roomName, CancellationToken cancellationToken);
}
