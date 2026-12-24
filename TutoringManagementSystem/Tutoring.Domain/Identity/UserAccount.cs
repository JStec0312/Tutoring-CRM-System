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

    public bool? Is16OrOlder { get; private set; }
    public DateTimeOffset? AgeDeclaredAtUtc { get; private set; }
    public string? ParentEmail { get; private set; }
    public ParentalConsentStatus ParentalConsent { get; private set; }
    public DateTimeOffset? ParentalDecisionAtUtc { get; private set; }
    public string? ParentalConsentVersion { get; private set; }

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

    public void DeclareStudentAge(bool? is16OrOlder, string? parentEmail, DateTimeOffset now)
    {
        if (Status != AccountStatus.PendingActivation || Is16OrOlder is not null ||
            !Roles.Contains(UserRole.Student))
        {
            throw new ArgumentException("Age can only be declared during student registration.");
        }
        if (is16OrOlder is null)
        {
            throw new ArgumentException("Answer whether you are 16 or older.");
        }
        if (!is16OrOlder.Value)
        {
            SetParentEmail(parentEmail);
            ParentalConsent = ParentalConsentStatus.Pending;
        }
        Is16OrOlder = is16OrOlder;
        AgeDeclaredAtUtc = now;
    }

    public void RecordParentalDecision(bool accepted, string version, DateTimeOffset now)
    {
        EnsureParentalConsentPending();
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new ArgumentException("The consent text version is required.");
        }
        if (accepted)
        {
            ParentalConsent = ParentalConsentStatus.Granted;
        }
        else
        {
            ParentalConsent = ParentalConsentStatus.Declined;
        }
        ParentalDecisionAtUtc = now;
        ParentalConsentVersion = version;
        if (accepted)
        {
            Activate();
        }
    }

    private void SetParentEmail(string? parentEmail)
    {
        if (string.IsNullOrWhiteSpace(parentEmail))
        {
            throw new ArgumentException("A parent or legal guardian email is required.");
        }
        if (parentEmail.Trim().Length > 320)
        {
            throw new ArgumentException("The parent email cannot exceed 320 characters.");
        }
        var address = new EmailAddress(parentEmail.Trim()).Value;
        if (string.Equals(address, Email.Value, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The parent email must differ from the student email.");
        }
        ParentEmail = address;
    }

    private void EnsureParentalConsentPending()
    {
        if (Status != AccountStatus.PendingActivation || Is16OrOlder != false ||
            ParentalConsent != ParentalConsentStatus.Pending)
        {
            throw new ArgumentException("This account is not awaiting parental consent.");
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
        ParentEmail = null;
        Status = AccountStatus.Deleted;
    }
}
