using Tutoring.Domain.Common;

namespace Tutoring.Domain.Identity;

public sealed class UserAccount
    : Entity<UserAccountId>
{
    private readonly List<UserAccountRole> _roleAssignments = new();

    private UserAccount()
    {
    }

    public EmailAddress Email { get; private set; } = null!;

    public PasswordHash? PasswordHash { get; private set; }

    public PersonalProfile Profile { get; private set; } = null!;

    public AccountStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public bool IsActive => Status == AccountStatus.Active;

    public IReadOnlyCollection<UserAccountRole> RoleAssignments => _roleAssignments.AsReadOnly();

    public IReadOnlyCollection<UserRole> Roles => _roleAssignments
        .Select(roleAssignment => roleAssignment.Role)
        .ToArray();
    
    public UserAccount(
        EmailAddress email,
        PasswordHash? passwordHash,
        PersonalProfile profile,
        DateTimeOffset createdAtUtc
        )
    {
        Email = email;
        PasswordHash = passwordHash;
        Status = AccountStatus.PendingActivation;
        CreatedAtUtc = createdAtUtc;
        Profile = profile;
    }

    public void AssignRole(UserRole role)
    {
        if (_roleAssignments.Any(roleAssignment => roleAssignment.Role == role))
        {
            return;
        }

        var roleAssignment = new UserAccountRole(this.Id, role);
        _roleAssignments.Add(roleAssignment);
    }

    public void Activate()
    {
        if (Status == AccountStatus.PendingActivation)
        {
            Status = AccountStatus.Active;
        }
    }

    public void UpdateProfile(PersonalProfile profile)
    {
        Profile = profile;
    }

    public void ChangePassword(PasswordHash passwordHash)
    {
        PasswordHash = passwordHash;
    }

    public void Delete()
    {
        Email = new EmailAddress($"deleted-{Id.Value:N}@deleted.invalid");
        Profile = new PersonalProfile("Deleted user");
        PasswordHash = null;
        Status = AccountStatus.Deleted;
    }
}
