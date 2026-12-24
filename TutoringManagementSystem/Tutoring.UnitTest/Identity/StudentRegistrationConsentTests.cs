using Tutoring.Domain.Common;
using Tutoring.Domain.Identity;

namespace Tutoring.UnitTest.Identity;

public sealed class StudentRegistrationConsentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AgeDeclaration_IsRequired_AndDoesNotMutateAccountWhenMissing()
    {
        var account = CreateStudent();
        Assert.Throws<ArgumentException>(() => account.DeclareStudentAge(null, null, Now));
        Assert.Null(account.Is16OrOlder);
        Assert.Null(account.AgeDeclaredAtUtc);
        Assert.False(account.IsActive);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("student@example.com")]
    [InlineData("STUDENT@example.com")]
    public void Under16_RequiresSeparateParentEmail(string? parentEmail)
    {
        var account = CreateStudent();
        Assert.Throws<ArgumentException>(() => account.DeclareStudentAge(false, parentEmail, Now));
        Assert.Null(account.Is16OrOlder);
        Assert.Null(account.ParentEmail);
    }

    [Fact]
    public void AtLeast16_ActivatesAfterEmailConfirmation()
    {
        var account = CreateStudent();
        account.DeclareStudentAge(true, null, Now);
        Assert.False(account.IsActive);
        account.Activate();
        Assert.True(account.IsActive);
        Assert.Equal(ParentalConsentStatus.NotRequired, account.ParentalConsent);
        Assert.Equal(Now, account.AgeDeclaredAtUtc);
    }

    [Fact]
    public void Under16_ParentalConsentAloneActivatesAccount()
    {
        var account = CreateStudent();
        account.DeclareStudentAge(false, " parent@example.com ", Now);
        Assert.False(account.IsActive);
        account.RecordParentalDecision(true, "v1", Now.AddMinutes(1));
        Assert.True(account.IsActive);
        Assert.Equal("parent@example.com", account.ParentEmail);
        Assert.Equal(ParentalConsentStatus.Granted, account.ParentalConsent);
        Assert.Equal("v1", account.ParentalConsentVersion);
        Assert.Equal(Now.AddMinutes(1), account.ParentalDecisionAtUtc);
    }

    [Fact]
    public void DeclinedConsent_LeavesAccountPendingAndCannotBeOverwritten()
    {
        var account = CreateStudent();
        account.DeclareStudentAge(false, "parent@example.com", Now);
        account.RecordParentalDecision(false, "v1", Now);
        Assert.False(account.IsActive);
        Assert.Equal(ParentalConsentStatus.Declined, account.ParentalConsent);
        Assert.Throws<ArgumentException>(() => account.RecordParentalDecision(true, "v1", Now));
        Assert.Throws<ArgumentException>(() => account.DeclareStudentAge(true, null, Now));
    }

    [Fact]
    public void DeclaredAge_CannotBeChangedToBypassConsent()
    {
        var account = CreateStudent();
        account.DeclareStudentAge(false, "parent@example.com", Now);
        Assert.Throws<ArgumentException>(() => account.DeclareStudentAge(true, null, Now));
        Assert.False(account.IsActive);
    }

    private static UserAccount CreateStudent()
    {
        var account = new UserAccount(new EmailAddress("student@example.com"),
            new PasswordHash("hash"), new PersonalProfile("student"), Now);
        account.AssignRole(UserRole.Student);
        return account;
    }
}
