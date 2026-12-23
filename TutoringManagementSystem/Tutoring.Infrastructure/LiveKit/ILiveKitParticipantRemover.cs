using Tutoring.Domain.Identity;

namespace Tutoring.Infrastructure.LiveKit;

public interface ILiveKitParticipantRemover
{
    Task RemoveAccountAsync(UserAccountId accountId, CancellationToken cancellationToken);
}
