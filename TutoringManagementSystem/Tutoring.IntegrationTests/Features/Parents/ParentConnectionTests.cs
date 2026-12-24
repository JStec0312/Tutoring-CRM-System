using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tutoring.Api.Features.Auth.Login;
using Tutoring.Api.Features.Parents.InviteStudent;
using Tutoring.Domain.Identity;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Infrastructure.Mailing;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Parents;

[Collection(IntegrationTestCollection.Name)]
public sealed class ParentConnectionTests(IntegrationTestFixture fixture) : IntegrationTestBase(fixture)
{
    private const string ParentEmail = "parent@example.com";
    private const string StudentEmail = "student@example.com";
    private const string Password = "Password123!";
    private const string InvitePath = "/api/parents/me/student-invitations";

    [Fact]
    public async Task InviteAndAccept_CreatesOnlyParentStudentLink_AndListsOnlyOwnStudents()
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        var student = await RegisterAsync("student", StudentEmail);
        var otherParent = await RegisterAsync("parent", "other-parent@example.com");
        var invitation = await InviteAsync(parent);
        var token = Token(invitation);
        Assert.Empty(await ReadStudentsAsync(parent));
        var stored = await ExecuteDbAsync(db => db.ParentInvitations.SingleAsync());
        Assert.NotEqual(token, stored.TokenHash);
        var payload = await ExecuteDbAsync(db => db.OutboxMessages.Where(x => x.Type == ParentInvitationCreatedIntegrationEvent.EventType)
            .Select(x => x.Payload).SingleAsync());
        var message = JsonSerializer.Deserialize<ParentInvitationCreatedIntegrationEvent>(payload)!;
        Assert.Equal(token, message.InvitationToken);
        Assert.Equal(StudentEmail, message.Email);
        Assert.Contains(ParentInvitationCreatedIntegrationEvent.EventType, Fixture.Services.GetRequiredService<EmailEventDispatcher>().SupportedEventTypes);

        using var preview = await SendAsync(HttpMethod.Get, "/api/parent-invitations/" + token, student);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var details = await preview.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("parent", details.GetProperty("parentName").GetString());
        using var accepted = await AcceptAsync(student, token);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(InvitationStatus.Accepted, await ExecuteDbAsync(db => db.ParentInvitations.Select(x => x.Status).SingleAsync()));
        var students = await ReadStudentsAsync(parent);
        Assert.Equal("student", Assert.Single(students).GetProperty("displayName").GetString());
        Assert.Empty(await ReadStudentsAsync(otherParent));
        Assert.Equal(1, await ExecuteDbAsync(db => db.ParentStudentLinks.CountAsync()));
        Assert.False(await ExecuteDbAsync(db => db.TutoringAgreements.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.StudentInvitations.AnyAsync()));
        using var repeated = await AcceptAsync(student, token);
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        using var duplicate = await SendAsync(HttpMethod.Post, InvitePath, parent, new { Email = StudentEmail });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var lessons = await SendAsync(HttpMethod.Get, "/api/lessons", parent);
        Assert.Equal(HttpStatusCode.Forbidden, lessons.StatusCode);
    }

    [Fact]
    public async Task Resend_InvalidatesPreviousLink_WithoutAffectingOtherParentsInvitation()
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        var other = await RegisterAsync("parent", "other@example.com");
        var student = await RegisterAsync("student", StudentEmail);
        var first = await InviteAsync(parent);
        var otherInvitation = await InviteAsync(other);
        var second = await InviteAsync(parent);
        using var expired = await AcceptAsync(student, Token(first));
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        using var accepted = await AcceptAsync(student, Token(second));
        using var otherAccepted = await AcceptAsync(student, Token(otherInvitation));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otherAccepted.StatusCode);
        Assert.Equal(2, await ExecuteDbAsync(db => db.ParentStudentLinks.CountAsync()));
    }

    [Fact]
    public async Task ConcurrentAcceptance_CreatesOneLink()
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        var student = await RegisterAsync("student", StudentEmail);
        var token = Token(await InviteAsync(parent));
        var responses = await Task.WhenAll(AcceptAsync(student, token), AcceptAsync(student, token));
        try
        {
            Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal(1, await ExecuteDbAsync(db => db.ParentStudentLinks.CountAsync()));
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [Theory]
    [InlineData("wrong-recipient", HttpStatusCode.Forbidden)]
    [InlineData("expired", HttpStatusCode.Conflict)]
    [InlineData("invalid", HttpStatusCode.NotFound)]
    [InlineData("deleted-parent", HttpStatusCode.Conflict)]
    public async Task Accept_InvalidInvitation_DoesNotCreateLink(string scenario, HttpStatusCode expected)
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        var student = await RegisterAsync("student", StudentEmail);
        var token = Token(await InviteAsync(parent));
        if (scenario == "wrong-recipient") student = await RegisterAsync("student", "wrong@example.com");
        if (scenario == "invalid") token = "not-a-token";
        if (scenario == "expired")
            await ExecuteDbAsync(async db => { await db.ParentInvitations.ExecuteUpdateAsync(x => x.SetProperty(i => i.ValidUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1))); });
        if (scenario == "deleted-parent")
            await ExecuteDbAsync(async db => { var account = await db.UserAccounts.SingleAsync(x => x.Email.Value == ParentEmail); account.Delete(); await db.SaveChangesAsync(); });
        using var preview = await SendAsync(HttpMethod.Get, "/api/parent-invitations/" + token, student);
        using var accept = await AcceptAsync(student, token);
        Assert.Equal(expected, preview.StatusCode);
        Assert.Equal(expected, accept.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.ParentStudentLinks.AnyAsync()));
    }

    [Theory]
    [InlineData("student", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task Invite_RequiresParentRole(string? role, HttpStatusCode expected)
    {
        string? token = null;
        if (role is not null) token = await RegisterAsync(role, StudentEmail);
        using var response = await SendAsync(HttpMethod.Post, InvitePath, token, new { Email = StudentEmail });
        Assert.Equal(expected, response.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.ParentInvitations.AnyAsync()));
    }

    [Theory]
    [InlineData("parent", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task Accept_RequiresStudentRole(string? role, HttpStatusCode expected)
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        await RegisterAsync("student", StudentEmail);
        var invitation = await InviteAsync(parent);
        string? token = null;
        if (role == "parent") token = parent;
        using var response = await SendAsync(HttpMethod.Post, "/api/parent-invitations/" + Token(invitation) + "/accept", token);
        Assert.Equal(expected, response.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.ParentStudentLinks.AnyAsync()));
    }

    [Fact]
    public async Task Invite_UnknownStudent_DoesNotQueueEmail()
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        using var response = await SendAsync(HttpMethod.Post, InvitePath, parent, new { Email = "unknown@example.com" });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.ParentInvitations.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.OutboxMessages.AnyAsync(x => x.Type == ParentInvitationCreatedIntegrationEvent.EventType)));
    }

    [Theory]
    [InlineData("parent")]
    [InlineData("student")]
    public async Task DeleteAccount_RemovesConnectionsInvitationsAndQueuedEmails(string role)
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        var student = await RegisterAsync("student", StudentEmail);
        var token = Token(await InviteAsync(parent));
        using var accepted = await AcceptAsync(student, token);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var bearer = parent;
        if (role == "student") bearer = student;
        using var deleted = await SendAsync(HttpMethod.Delete, "/api/users/me", bearer, new { ConfirmDeletion = true });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.ParentStudentLinks.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.ParentInvitations.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.OutboxMessages.AnyAsync(x => x.Type == ParentInvitationCreatedIntegrationEvent.EventType)));
    }

    [Fact]
    public async Task Bootstrap_CreatesParentAndCanBeRepeatedOnExistingData()
    {
        var sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestAssets", "bootstrap.sql"));
        await ExecuteDbAsync(async db => { await db.Database.ExecuteSqlRawAsync(sql); });
        await ExecuteDbAsync(async db => { await db.Database.ExecuteSqlRawAsync(sql); });
        var parent = await ExecuteDbAsync(db => db.UserAccounts.Include(x => x.RoleAssignments)
            .SingleAsync(x => x.Email.Value == "parent.dev@test.pl"));
        Assert.Equal(AccountStatus.Active, parent.Status);
        Assert.Equal(UserRole.Parent, Assert.Single(parent.Roles));
        Assert.Equal(4, await ExecuteDbAsync(db => db.UserAccounts.CountAsync()));
        var session = await LoginAsync("parent.dev@test.pl", Password);
        Assert.Empty(await ReadStudentsAsync(session.Login.AccessToken));
    }

    [Fact]
    public async Task PendingInvitations_AreParentScopedAvailableAndDoNotExposeTokens()
    {
        var parent = await RegisterAsync("parent", ParentEmail);
        var other = await RegisterAsync("parent", "other-parent@example.com");
        var student = await RegisterAsync("student", StudentEmail);
        var expired = await InviteAsync(parent);
        var current = await InviteAsync(parent);
        var otherInvitation = await InviteAsync(other);
        using var list = await SendAsync(HttpMethod.Get, InvitePath, parent);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.True(list.Headers.CacheControl?.NoStore);
        var json = await list.Content.ReadAsStringAsync();
        var entries = (await list.Content.ReadFromJsonAsync<JsonElement[]>())!;
        Assert.Equal(current.InvitationId, Assert.Single(entries).GetProperty("invitationId").GetGuid());
        Assert.Equal(StudentEmail, entries[0].GetProperty("email").GetString());
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("invitationUrl", json, StringComparison.OrdinalIgnoreCase);
        using var accepted = await AcceptAsync(student, Token(current));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using var afterAcceptance = await SendAsync(HttpMethod.Get, InvitePath, parent);
        Assert.Equal("[]", await afterAcceptance.Content.ReadAsStringAsync());
        await ExecuteDbAsync(async db =>
        {
            await db.ParentInvitations.Where(invitation => invitation.Id == new Tutoring.Domain.Parents.ParentInvitationId(otherInvitation.InvitationId))
                .ExecuteUpdateAsync(setters => setters.SetProperty(invitation => invitation.ValidUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        });
        using var afterExpiry = await SendAsync(HttpMethod.Get, InvitePath, other);
        Assert.Equal("[]", await afterExpiry.Content.ReadAsStringAsync());
        using var anonymous = await Client.GetAsync(InvitePath);
        using var wrongRole = await SendAsync(HttpMethod.Get, InvitePath, student);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
    }

    private async Task<string> RegisterAsync(string role, string email)
    {
        using var response = await Client.PostAsJsonAsync("/api/auth/register/" + role,
            new { Email = email, Password, UserName = email.Split('@')[0], Is16OrOlder = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await ConfirmEmailAsync(await GetVerificationTokenAsync(email));
        return (await LoginAsync(email, Password)).Login.AccessToken;
    }
    private async Task<InviteStudentResponse> InviteAsync(string parent)
    {
        using var response = await SendAsync(HttpMethod.Post, InvitePath, parent, new { Email = StudentEmail });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<InviteStudentResponse>())!;
    }
    private Task<HttpResponseMessage> AcceptAsync(string student, string token) =>
        SendAsync(HttpMethod.Post, "/api/parent-invitations/" + token + "/accept", student);
    private async Task<JsonElement[]> ReadStudentsAsync(string parent)
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/parents/me/students", parent);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement[]>())!;
    }
    private static string Token(InviteStudentResponse invitation) => new Uri(invitation.InvitationUrl).Segments.Last();
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? bearer, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }
}
