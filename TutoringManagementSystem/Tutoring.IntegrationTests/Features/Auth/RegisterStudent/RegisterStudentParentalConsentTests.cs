using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.Authentication.ParentalConsent;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Auth;

[Collection(IntegrationTestCollection.Name)]
public sealed class RegisterStudentParentalConsentTests(IntegrationTestFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Email = "young-student@example.com";
    private const string Password = "Password123!";

    [Theory]
    [InlineData(null, null)]
    [InlineData(false, null)]
    [InlineData(false, "young-student@example.com")]
    [InlineData(false, "YOUNG-STUDENT@example.com")]
    public async Task Register_MissingAgeOrSeparateParentEmail_RejectsWithoutSaving(bool? age, string? parentEmail)
    {
        using var response = await RegisterAsync(age, parentEmail);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.UserAccounts.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.Students.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.OutboxMessages.AnyAsync()));
    }

    [Fact]
    public async Task Register_Under16_SavesOnlyParentVerificationAndConsentRequestAtomically()
    {
        using var response = await RegisterAsync();
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("parentalConsentRequired").GetBoolean());
        var account = await GetAccountAsync();
        Assert.False(account.Is16OrOlder);
        Assert.NotNull(account.AgeDeclaredAtUtc);
        Assert.Equal("parent@example.com", account.ParentEmail);
        Assert.Equal(ParentalConsentStatus.Pending, account.ParentalConsent);
        Assert.False(account.IsActive);
        Assert.Equal(1, await ExecuteDbAsync(db => db.OutboxMessages.CountAsync()));
        Assert.False(await ExecuteDbAsync(db => db.EmailVerificationTokens.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.OutboxMessages
            .AnyAsync(message => message.Type == UserRegisteredIntegrationEvent.EventType)));
        var request = await ExecuteDbAsync(db => db.ParentalConsentRequests.SingleAsync());
        Assert.Equal(account.Id, request.UserAccountId);
        Assert.Equal(ParentalConsentRequest.HashToken(await GetParentTokenAsync()), request.DecisionTokenHash);
        Assert.Null(request.UsedAtUtc);
        Assert.False(await ExecuteDbAsync(db => db.RefreshTokens.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.ParentStudentLinks.AnyAsync()));
    }

    [Fact]
    public async Task Under16_ParentTokenCannotActivateAccountThroughStudentEmailEndpoint()
    {
        using var registration = await RegisterAsync();
        var token = await GetParentTokenAsync();
        using var response = await Client.GetAsync("/api/auth/email/confirm?token=" + token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False((await GetAccountAsync()).IsActive);
        Assert.Null((await ExecuteDbAsync(db => db.ParentalConsentRequests.SingleAsync())).UsedAtUtc);
    }

    [Fact]
    public async Task ReadConsent_DoesNotGrantConsentOrConsumeToken()
    {
        using var registration = await RegisterAsync();
        var token = await GetParentTokenAsync();
        using var response = await Client.GetAsync("/api/auth/parental-consent?token=" + token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var details = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(ParentalConsentText.Version, details.GetProperty("consentVersion").GetString());
        Assert.Equal(ParentalConsentText.Text, details.GetProperty("consentText").GetString());
        Assert.Equal(ParentalConsentStatus.Pending, (await GetAccountAsync()).ParentalConsent);
        Assert.Null((await ExecuteDbAsync(db => db.ParentalConsentRequests.SingleAsync())).UsedAtUtc);
    }

    [Fact]
    public async Task Activate_ParentalConsentAloneAllowsStudentToLogIn()
    {
        using var registration = await RegisterAsync();
        var parentToken = await GetParentTokenAsync();
        Assert.False((await GetAccountAsync()).IsActive);
        using var loginBefore = await Client.PostAsJsonAsync("/api/auth/login", new { Email, Password });
        Assert.Equal(HttpStatusCode.Forbidden, loginBefore.StatusCode);
        using var decision = await DecideAsync(parentToken, true);
        Assert.Equal(HttpStatusCode.NoContent, decision.StatusCode);
        var account = await GetAccountAsync();
        Assert.True(account.IsActive);
        Assert.Equal(ParentalConsentStatus.Granted, account.ParentalConsent);
        Assert.NotNull(account.ParentalDecisionAtUtc);
        Assert.Equal(ParentalConsentText.Version, account.ParentalConsentVersion);
        using var loginAfter = await Client.PostAsJsonAsync("/api/auth/login", new { Email, Password });
        Assert.Equal(HttpStatusCode.OK, loginAfter.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.EmailVerificationTokens.AnyAsync()));
    }

    [Fact]
    public async Task Register_AtLeast16_UsesExistingStudentEmailConfirmation()
    {
        using var registration = await RegisterAsync(true, null);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var body = await registration.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("parentalConsentRequired").GetBoolean());
        Assert.False((await GetAccountAsync()).IsActive);
        Assert.False(await ExecuteDbAsync(db => db.ParentalConsentRequests.AnyAsync()));
        Assert.Equal(1, await ExecuteDbAsync(db => db.OutboxMessages.CountAsync()));
        await ConfirmEmailAsync(await GetVerificationTokenAsync(Email));
        Assert.True((await GetAccountAsync()).IsActive);
    }

    [Fact]
    public async Task Decline_PreventsActivationAndCannotBeOverwritten()
    {
        using var registration = await RegisterAsync();
        var token = await GetParentTokenAsync();
        using var decision = await DecideAsync(token, false);
        Assert.Equal(HttpStatusCode.NoContent, decision.StatusCode);
        using var replay = await DecideAsync(token, true);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        var account = await GetAccountAsync();
        Assert.Equal(ParentalConsentStatus.Declined, account.ParentalConsent);
        Assert.False(account.IsActive);
        using var login = await Client.PostAsJsonAsync("/api/auth/login", new { Email, Password });
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task ExpiredConsent_CannotBeReadOrGranted()
    {
        using var registration = await RegisterAsync();
        var token = await GetParentTokenAsync();
        await ExecuteDbAsync(async db =>
        {
            var request = await db.ParentalConsentRequests.SingleAsync();
            db.Entry(request).Property(item => item.ExpiresAtUtc).CurrentValue = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });
        using var read = await Client.GetAsync("/api/auth/parental-consent?token=" + token);
        using var decision = await DecideAsync(token, true);
        Assert.Equal(HttpStatusCode.BadRequest, read.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, decision.StatusCode);
        Assert.Equal(ParentalConsentStatus.Pending, (await GetAccountAsync()).ParentalConsent);
    }

    [Fact]
    public async Task WrongConsentVersionOrMissingDecision_DoesNotConsumeToken()
    {
        using var registration = await RegisterAsync();
        var token = await GetParentTokenAsync();
        using var wrongVersion = await DecideAsync(token, true, "old-version");
        using var missingDecision = await Client.PostAsJsonAsync("/api/auth/parental-consent/decision",
            new { Token = token, ConsentVersion = ParentalConsentText.Version });
        Assert.Equal(HttpStatusCode.BadRequest, wrongVersion.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingDecision.StatusCode);
        Assert.Null((await ExecuteDbAsync(db => db.ParentalConsentRequests.SingleAsync())).UsedAtUtc);
        Assert.Equal(ParentalConsentStatus.Pending, (await GetAccountAsync()).ParentalConsent);
    }

    [Fact]
    public async Task ConcurrentParentDecisions_ConsumeTokenOnlyOnce()
    {
        using var registration = await RegisterAsync();
        var parentToken = await GetParentTokenAsync();
        var responses = await Task.WhenAll(
            DecideAsync(parentToken, true),
            DecideAsync(parentToken, false));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.BadRequest);
        var account = await GetAccountAsync();
        if (responses[0].IsSuccessStatusCode)
        {
            Assert.Equal(ParentalConsentStatus.Granted, account.ParentalConsent);
            Assert.True(account.IsActive);
        }
        else
        {
            Assert.Equal(ParentalConsentStatus.Declined, account.ParentalConsent);
            Assert.False(account.IsActive);
        }
        foreach (var response in responses)
        {
            response.Dispose();
        }
        using var replay = await DecideAsync(parentToken, true);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
    }

    private Task<HttpResponseMessage> RegisterAsync(bool? is16OrOlder = false, string? parentEmail = "parent@example.com")
    {
        return Client.PostAsJsonAsync("/api/auth/register/student",
            new { Email, Password, UserName = "young-student", Is16OrOlder = is16OrOlder, ParentEmail = parentEmail });
    }

    private Task<UserAccount> GetAccountAsync() => ExecuteDbAsync(db => db.UserAccounts.SingleAsync());

    private async Task<string> GetParentTokenAsync()
    {
        var payload = await ExecuteDbAsync(db => db.OutboxMessages
            .Where(message => message.Type == ParentalConsentRequestedEvent.EventType)
            .Select(message => message.Payload).SingleAsync());
        return JsonSerializer.Deserialize<ParentalConsentRequestedEvent>(payload)!.Token;
    }

    private Task<HttpResponseMessage> DecideAsync(string token, bool accepted, string version = ParentalConsentText.Version)
    {
        return Client.PostAsJsonAsync("/api/auth/parental-consent/decision",
            new { Token = token, Accepted = accepted, ConsentVersion = version });
    }
}
