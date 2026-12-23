using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Students.GetReceivedInvitations;
using Tutoring.Domain.Identity;
using Tutoring.Domain.StudentInvitations;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Students.ReceivedInvitations;

[Collection(IntegrationTestCollection.Name)]
public sealed class ReceivedInvitationTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc => DateTimeOffset.UtcNow;
    private const string Endpoint = "/api/students/me/invitations";
    private const string Email = "invited-student@test.pl";

    [Fact]
    public async Task Inbox_ShowsOnlyInvitedStudentPendingTutorAndParentInvitations_WithoutCredentials()
    {
        var actors = await CreateActorsAsync();
        var tutorId = await InviteAsync("Tutor", actors.Tutor.AccessToken);
        var parentId = await InviteAsync("Parent", actors.ParentToken);
        using var response = await GetAsync(actors.Student.AccessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var invitations = (await response.Content.ReadFromJsonAsync<ReceivedInvitationResponse[]>())!;
        Assert.Equal(2, invitations.Length);
        Assert.Equal(parentId, Assert.Single(invitations, item => item.Type == "Parent").InvitationId);
        var tutor = Assert.Single(invitations, item => item.Type == "Tutor");
        Assert.Equal(tutorId, tutor.InvitationId);
        Assert.Equal("Mathematics", tutor.Subject);
        Assert.Equal("Tutor agreement", tutor.Title);
        Assert.Equal("inviting-tutor", tutor.SenderName);
        Assert.Equal("inviting-parent", Assert.Single(invitations, item => item.Type == "Parent").SenderName);
        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", json, StringComparison.OrdinalIgnoreCase);
        var outsider = await CreateStudentAsync("other-student@test.pl", "other-student");
        using var other = await GetAsync(outsider.AccessToken);
        Assert.Equal("[]", await other.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("Tutor")]
    [InlineData("Parent")]
    public async Task InboxAcceptance_ReusesExistingFlow_AndRemovesInvitation(string type)
    {
        var actors = await CreateActorsAsync();
        var sender = actors.ParentToken;
        if (type == "Tutor") sender = actors.Tutor.AccessToken;
        var id = await InviteAsync(type, sender);
        using var accepted = await AcceptAsync(id, type, actors.Student.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        using var inbox = await GetAsync(actors.Student.AccessToken);
        Assert.Equal("[]", await inbox.Content.ReadAsStringAsync());
        if (type == "Tutor")
        {
            Assert.Equal(1, await ExecuteDbAsync(db => db.TutoringAgreements.CountAsync()));
            Assert.False(await ExecuteDbAsync(db => db.ParentStudentLinks.AnyAsync()));
        }
        else
        {
            Assert.Equal(1, await ExecuteDbAsync(db => db.ParentStudentLinks.CountAsync()));
            Assert.False(await ExecuteDbAsync(db => db.TutoringAgreements.AnyAsync()));
        }
        using var repeat = await AcceptAsync(id, type, actors.Student.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
    }

    [Theory]
    [InlineData("Tutor")]
    [InlineData("Parent")]
    public async Task InboxAcceptance_RejectsWrongRecipientAndMissingId(string type)
    {
        var actors = await CreateActorsAsync();
        var sender = actors.ParentToken;
        if (type == "Tutor") sender = actors.Tutor.AccessToken;
        var id = await InviteAsync(type, sender);
        var outsider = await CreateStudentAsync("wrong-recipient@test.pl", "wrong-recipient");
        using var mismatch = await AcceptAsync(id, type, outsider.AccessToken);
        using var missing = await AcceptAsync(Guid.NewGuid(), type, actors.Student.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.TutoringAgreements.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.ParentStudentLinks.AnyAsync()));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("used")]
    [InlineData("deleted-sender")]
    public async Task Inbox_OmitsUnavailableInvitations(string reason)
    {
        var actors = await CreateActorsAsync();
        await InviteAsync("Tutor", actors.Tutor.AccessToken);
        await InviteAsync("Parent", actors.ParentToken);
        await ExecuteDbAsync(async db =>
        {
            if (reason == "expired")
            {
                await db.StudentInvitations.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ValidUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
                await db.ParentInvitations.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ValidUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
            }
            else if (reason == "used")
            {
                await db.StudentInvitations.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, InvitationStatus.Accepted));
                await db.ParentInvitations.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, InvitationStatus.Expired));
            }
            else
            {
                foreach (var account in await db.UserAccounts.Where(x => x.Email.Value != Email).ToListAsync()) account.Delete();
                await db.SaveChangesAsync();
            }
        });
        using var response = await GetAsync(actors.Student.AccessToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ResentInvitations_ShowOnlyTheNewOnes()
    {
        var actors = await CreateActorsAsync();
        var firstTutor = await InviteAsync("Tutor", actors.Tutor.AccessToken);
        var firstParent = await InviteAsync("Parent", actors.ParentToken);
        var lastTutor = await InviteAsync("Tutor", actors.Tutor.AccessToken);
        var lastParent = await InviteAsync("Parent", actors.ParentToken);
        using var response = await GetAsync(actors.Student.AccessToken);
        var invitations = (await response.Content.ReadFromJsonAsync<ReceivedInvitationResponse[]>())!;
        Assert.Equal(2, invitations.Length);
        Assert.DoesNotContain(invitations, item => item.InvitationId == firstTutor || item.InvitationId == firstParent);
        Assert.Contains(invitations, item => item.InvitationId == lastTutor);
        Assert.Contains(invitations, item => item.InvitationId == lastParent);
    }

    [Theory]
    [InlineData("Tutor")]
    [InlineData("Parent")]
    public async Task ConcurrentAcceptance_CreatesOnlyOneResult(string type)
    {
        var actors = await CreateActorsAsync();
        var sender = actors.ParentToken;
        if (type == "Tutor") sender = actors.Tutor.AccessToken;
        var id = await InviteAsync(type, sender);
        var responses = await Task.WhenAll(AcceptAsync(id, type, actors.Student.AccessToken), AcceptAsync(id, type, actors.Student.AccessToken));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal(1, await ExecuteDbAsync(async db => await db.TutoringAgreements.CountAsync() + await db.ParentStudentLinks.CountAsync()));
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [Fact]
    public async Task InboxAndAcceptance_RequireStudentRoleAndValidateType()
    {
        var actors = await CreateActorsAsync();
        using var anonymous = await Client.GetAsync(Endpoint);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        foreach (var token in new[] { actors.Tutor.AccessToken, actors.ParentToken })
        {
            using var forbidden = await GetAsync(token);
            using var acceptance = await AcceptAsync(Guid.NewGuid(), "Tutor", token);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, acceptance.StatusCode);
        }
        using var invalid = await AcceptAsync(Guid.NewGuid(), "Administrator", actors.Student.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private async Task<(TestTutor Tutor, TestStudent Student, string ParentToken)> CreateActorsAsync()
    {
        var student = await CreateStudentAsync(Email, "invited-student");
        var tutor = await CreateTutorAsync("inviting-tutor@test.pl", "inviting-tutor");
        const string parentEmail = "inviting-parent@test.pl";
        using var response = await Client.PostAsJsonAsync("/api/auth/register/parent", new { Email = parentEmail, UserName = "inviting-parent", Password = "Password123!" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await ConfirmEmailAsync(await GetVerificationTokenAsync(parentEmail));
        return (tutor, student, (await LoginAsync(parentEmail, "Password123!")).Login.AccessToken);
    }
    private async Task<Guid> InviteAsync(string type, string token)
    {
        var path = "/api/parents/me/student-invitations";
        if (type == "Tutor") path = "/api/tutors/me/student-invitations";
        using var request = CreateAuthorizedRequest(HttpMethod.Post, path, token);
        request.Content = JsonContent.Create(new { Email, Title = "Tutor agreement", Subject = "Mathematics", HourlyRate = 80 });
        using var response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("invitationId").GetGuid();
    }
    private async Task<HttpResponseMessage> GetAsync(string token)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, Endpoint, token);
        return await Client.SendAsync(request);
    }
    private async Task<HttpResponseMessage> AcceptAsync(Guid id, string type, string token)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, Endpoint + $"/{id}/accept", token);
        request.Content = JsonContent.Create(new { Type = type });
        return await Client.SendAsync(request);
    }
}
