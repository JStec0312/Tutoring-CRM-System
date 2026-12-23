using Tutoring.Domain.Common;
namespace Tutoring.Domain.Parents;
public readonly record struct ParentInvitationId(Guid Value) : DomainId<ParentInvitationId>
{
    public static ParentInvitationId New() => new(Guid.NewGuid());
}
