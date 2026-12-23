using Tutoring.Domain.Common;
using Tutoring.Domain.Identity;
using Tutoring.Domain.StudentInvitations;
namespace Tutoring.Domain.Parents;

public sealed class ParentInvitation : Entity<ParentInvitationId>
{
    private ParentInvitation() { }
    public UserAccountId ParentAccountId { get; private set; }
    public UserAccount ParentAccount { get; private set; } = null!;
    public EmailAddress Recipient { get; private set; } = null!;
    public string TokenHash { get; private set; } = null!;
    public InvitationStatus Status { get; private set; }
    public DateTimeOffset ValidUntilUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public ParentInvitation(UserAccountId parentAccountId, EmailAddress recipient,
        string tokenHash, DateTimeOffset validUntilUtc, DateTimeOffset createdAtUtc)
    {
        ParentAccountId = parentAccountId;
        Recipient = recipient;
        TokenHash = tokenHash;
        ValidUntilUtc = validUntilUtc;
        CreatedAtUtc = createdAtUtc;
        Status = InvitationStatus.Created;
    }

    public void Expire() => Status = InvitationStatus.Expired;
}
