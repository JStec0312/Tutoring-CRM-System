using Tutoring.Domain.Common;
using Tutoring.Domain.Identity;

namespace Tutoring.UnitTest.Identity;

public class UserAccountTest
{
    [Fact]
    public void Delete_RemovesCredentialsAndCannotBeReactivated()
    {
        var account = CreateUserAccount();
        account.Activate();
        var accountId = account.Id;
        account.Delete();
        var anonymousEmail = account.Email;
        account.Delete();
        account.Activate();

        Assert.Equal(accountId, account.Id);
        Assert.Equal(anonymousEmail, account.Email);
        Assert.Equal($"deleted-{account.Id.Value:N}@deleted.invalid", account.Email.Value);
        Assert.Equal("Deleted user", account.Profile.UserName);
        Assert.Null(account.PasswordHash);
        Assert.Equal(AccountStatus.Deleted, account.Status);
        Assert.False(account.IsActive);
    }

    [Fact]
    public void Delete_UsesDifferentAnonymousEmailsForDifferentAccounts()
    {
        var first = CreateUserAccount();
        var second = CreateUserAccount();
        first.Delete();
        second.Delete();
        Assert.NotEqual(first.Email, second.Email);
    }

    private static readonly DateTimeOffset CreatedAtUtc = new(2026, 8, 21, 18, 0, 0, TimeSpan.Zero);

    private static UserAccount CreateUserAccount()
    {
        var email = new EmailAddress("test@example.com");
        var passwordHash = new PasswordHash("hashed-value");
        var profile = new PersonalProfile("john.doe");

        return new UserAccount(email, passwordHash, profile, CreatedAtUtc);
    }

    [Fact]
    public void Create_withValidData_ShouldSucceed()
    {
        var email = new EmailAddress("test@example.com");
        var passwordHash = new PasswordHash("hashed-value");
        var profile = new PersonalProfile("john.doe");

        var userAccount = new UserAccount(email, passwordHash, profile, CreatedAtUtc);

        Assert.Equal(email, userAccount.Email);
        Assert.Equal(passwordHash, userAccount.PasswordHash);
        Assert.Equal(profile, userAccount.Profile);
        Assert.Equal(AccountStatus.PendingActivation, userAccount.Status);
        Assert.Empty(userAccount.Roles);
        Assert.Empty(userAccount.RoleAssignments);
        Assert.NotEqual(Guid.Empty, userAccount.Id.Value);
        Assert.Equal(CreatedAtUtc, userAccount.CreatedAtUtc);
    }

    [Fact]
    public void AssignRole_withNewRole_ShouldAddRole()
    {
        var userAccount = CreateUserAccount();

        userAccount.AssignRole(UserRole.Tutor);

        Assert.Single(userAccount.Roles);
        Assert.Contains(UserRole.Tutor, userAccount.Roles);
    }

    [Fact]
    public void AssignRole_withDuplicateRole_ShouldNotAddDuplicate()
    {
        var userAccount = CreateUserAccount();

        userAccount.AssignRole(UserRole.Tutor);
        userAccount.AssignRole(UserRole.Tutor);

        Assert.Single(userAccount.Roles);
    }

    [Fact]
    public void AssignRole_withMultipleDifferentRoles_ShouldAddAllRoles()
    {
        var userAccount = CreateUserAccount();

        userAccount.AssignRole(UserRole.Tutor);
        userAccount.AssignRole(UserRole.Student);

        Assert.Equal(2, userAccount.Roles.Count);
        Assert.Contains(UserRole.Tutor, userAccount.Roles);
        Assert.Contains(UserRole.Student, userAccount.Roles);
    }

    [Fact]
    public void ChangePassword_withNewPasswordHash_ShouldUpdatePasswordHash()
    {
        var userAccount = CreateUserAccount();
        var newPasswordHash = new PasswordHash("new-hashed-value");

        userAccount.ChangePassword(newPasswordHash);

        Assert.Same(newPasswordHash, userAccount.PasswordHash);
        Assert.Equal("new-hashed-value", userAccount.PasswordHash?.Value);
    }

    [Fact]
    public void PasswordlessAccount_CanSetPasswordLater()
    {
        var account = new UserAccount(
            new EmailAddress("google@example.com"), passwordHash: null,
            new PersonalProfile("google-user"), DateTimeOffset.UtcNow);

        Assert.Null(account.PasswordHash);

        var newPasswordHash = new PasswordHash("new-hashed-value");
        account.ChangePassword(newPasswordHash);

        Assert.Same(newPasswordHash, account.PasswordHash);
    }
}
