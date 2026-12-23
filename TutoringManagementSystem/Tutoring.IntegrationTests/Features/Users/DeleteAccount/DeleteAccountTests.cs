using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Users.DeleteAccount;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Billing;
using Tutoring.Api.Features.Lessons.GetMyLessons;
using Tutoring.Domain.LearningMaterials;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Infrastructure.FileStorage;
using Tutoring.Infrastructure.Authentication.Google;
using Tutoring.Domain.Common;
using Tutoring.Domain.StudentInvitations;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Users.DeleteAccount;

[Collection(IntegrationTestCollection.Name)]
public sealed class DeleteAccountTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc => DateTimeOffset.UtcNow.AddDays(-10);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_PreservesHistoryAndOtherParticipantAndBlocksOldAccessToken(bool deleteTutor)
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "Tutor");
        var student = await CreateStudentAsync("student@test.pl", "Student");
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var pastId = await CreateLessonAsync(agreementId, DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(-2).AddHours(1));
        var futureId = await CreateLessonAsync(agreementId, DateTimeOffset.UtcNow.AddDays(2), DateTimeOffset.UtcNow.AddDays(2).AddHours(1));
        var email = "student@test.pl";
        var token = student.AccessToken;
        var otherToken = tutor.AccessToken;
        if (deleteTutor)
        {
            email = tutor.Email;
            token = tutor.AccessToken;
            otherToken = student.AccessToken;
        }
        var accountId = await ExecuteDbAsync(db => db.UserAccounts.Where(user => user.Email.Value == email)
            .Select(user => user.Id).SingleAsync());

        await ExecuteDbAsync(async db =>
        {
            db.GoogleSignInAccountLinks.Add(new GoogleSignInAccountLink("google-subject", accountId));
            db.GoogleSignInContinuations.Add(new GoogleSignInContinuation(
                new string('A', 64), "google-subject", email, accountId, DateTimeOffset.UtcNow.AddMinutes(5)));
            var tutorId = await db.Tutors.Select(item => item.Id).SingleAsync();
            db.StudentInvitations.Add(new StudentInvitation(tutorId, new EmailAddress(email),
                new string('B', 64), new AgreementTitle("Invitation"), null, new Subject("Math"),
                DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow));
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(pastId));
            lesson.Complete(DateTimeOffset.UtcNow);
            var billing = new BillingAccount(new TutoringAgreementId(agreementId), DateTimeOffset.UtcNow);
            var charge = billing.AddLessonCharge(lesson.Id, new Money(100, new Currency("PLN")), DateTimeOffset.UtcNow);
            billing.MarkChargeAsPaid(charge.Id, DateTimeOffset.UtcNow, null);
            db.BillingAccounts.Add(billing);
            db.LearningMaterials.Add(new LearningMaterial(new TutoringAgreementId(agreementId), null, accountId,
                "Private file", new FileDescriptor("private.pdf", "application/pdf", new FileSize(10),
                    new StorageLocation("private.pdf")), DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        });

        using var request = CreateAuthorizedRequest(HttpMethod.Delete, "/api/users/me", token);
        request.Content = JsonContent.Create(new DeleteAccountRequest(true));
        var response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Deleted", (await response.Content.ReadFromJsonAsync<DeleteAccountResponse>())!.Status);
        Assert.True(HasRefreshTokenDeletionCookie(response));

        await ExecuteDbAsync(async db =>
        {
            var account = await db.UserAccounts.SingleAsync(user => user.Id == accountId);
            Assert.Equal(AccountStatus.Deleted, account.Status);
            Assert.Equal("Deleted user", account.Profile.UserName);
            Assert.EndsWith("@deleted.invalid", account.Email.Value);
            Assert.Null(account.PasswordHash);
            Assert.False(await db.RefreshTokens.AnyAsync(item => item.UserAccountId == accountId));
            Assert.False(await db.PasswordResetTokens.AnyAsync(item => item.UserAccountId == accountId));
            Assert.False(await db.EmailVerificationTokens.AnyAsync(item => item.UserAccountId == accountId));
            Assert.False(await db.GoogleSignInAccountLinks.AnyAsync(item => item.AccountId == accountId));
            Assert.False(await db.GoogleSignInContinuations.AnyAsync(item => item.AccountId == accountId));
            Assert.False(await db.StudentInvitations.AnyAsync());
            Assert.Equal(AgreementStatus.Ended, (await db.TutoringAgreements.SingleAsync()).Status);
            Assert.Equal(LessonStatus.Completed, (await db.Lessons.SingleAsync(item => item.Id == new LessonId(pastId))).Status);
            Assert.Equal(LessonStatus.Cancelled, (await db.Lessons.SingleAsync(item => item.Id == new LessonId(futureId))).Status);
            Assert.Equal(MaterialStatus.Deleted, (await db.LearningMaterials.SingleAsync()).Status);
            Assert.True(await db.OutboxMessages.AnyAsync(item => item.Type == LearningMaterialCleanup.MessageType));
            var other = await db.UserAccounts.SingleAsync(user => user.Id != accountId);
            Assert.Equal(AccountStatus.Active, other.Status);
            Assert.NotNull(other.PasswordHash);
            Assert.False(await db.OutboxMessages.AnyAsync(item => item.Payload.Contains(email)));
            if (!deleteTutor)
            {
                Assert.Equal("Deleted user", (await db.Students.SingleAsync()).DisplayName.Value);
            }
        });

        using var oldAccess = CreateAuthorizedRequest(HttpMethod.Get, "/api/users/me/profile", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.SendAsync(oldAccess)).StatusCode);
        var historyUrl = "/api/lessons?tutorOnly=true";
        if (deleteTutor)
        {
            historyUrl = "/api/lessons";
        }
        using var otherAccess = CreateAuthorizedRequest(HttpMethod.Get, historyUrl, otherToken);
        var historyResponse = await Client.SendAsync(otherAccess);
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<LessonPageResponse>();
        Assert.NotNull(history);
        Assert.Equal(2, history.TotalCount);
        var pastLesson = Assert.Single(history.Items, lesson => lesson.LessonId == pastId);
        Assert.Equal(100m, Assert.Single(pastLesson.Charges).Amount);
        Assert.NotNull(Assert.Single(pastLesson.Charges).PaidAtUtc);
        if (deleteTutor)
        {
            Assert.Equal("Deleted user", pastLesson.TutorUserName);
        }
        else
        {
            Assert.Equal("Deleted user", pastLesson.StudentDisplayName);
        }
    }

    [Fact]
    public async Task Delete_WithoutConfirmation_DoesNotChangeAccount()
    {
        var student = await CreateStudentAsync("student@test.pl", "Student");
        using var request = CreateAuthorizedRequest(HttpMethod.Delete, "/api/users/me", student.AccessToken);
        request.Content = JsonContent.Create(new DeleteAccountRequest(false));
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(request)).StatusCode);
        Assert.Equal(AccountStatus.Active, await ExecuteDbAsync(db => db.UserAccounts.Select(user => user.Status).SingleAsync()));
    }

    [Fact]
    public async Task Delete_WithoutAuthentication_ReturnsUnauthorized()
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/users/me")
        {
            Content = JsonContent.Create(new DeleteAccountRequest(true))
        };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.SendAsync(request)).StatusCode);
    }
}
