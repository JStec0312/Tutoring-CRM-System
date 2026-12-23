using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Identity;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Auth.RegisterParent;

[Collection(IntegrationTestCollection.Name)]
public sealed class RegisterParentTests(IntegrationTestFixture fixture) : IntegrationTestBase(fixture)
{
    private const string Email = "parent@example.com";
    private const string Password = "Password123!";
    private const string Endpoint = "/api/auth/register/parent";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Parent_CanRegisterConfirmLoginAndRefresh_WithoutStudentAccess(bool native)
    {
        using var registration = await Client.PostAsJsonAsync(Endpoint,
            new { Email, Password, UserName = "parent" });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var account = await ExecuteDbAsync(db => db.UserAccounts.Include(user => user.RoleAssignments).SingleAsync());
        Assert.Equal(AccountStatus.PendingActivation, account.Status);
        Assert.Equal(UserRole.Parent, Assert.Single(account.Roles));
        Assert.False(await ExecuteDbAsync(db => db.Students.AnyAsync()));
        Assert.False(await ExecuteDbAsync(db => db.Tutors.AnyAsync()));

        var loginEndpoint = "/api/auth/login";
        var refreshEndpoint = "/api/auth/refresh";
        if (native)
        {
            loginEndpoint = "/api/auth/mobile/login";
            refreshEndpoint = "/api/auth/mobile/refresh";
        }
        using var inactive = await Client.PostAsJsonAsync(loginEndpoint, new { Email, Password });
        Assert.Equal(HttpStatusCode.Forbidden, inactive.StatusCode);
        Assert.False(await ExecuteDbAsync(db => db.RefreshTokens.AnyAsync()));
        await ConfirmEmailAsync(await GetVerificationTokenAsync(Email));

        using var wrongPassword = await Client.PostAsJsonAsync(loginEndpoint, new { Email, Password = "WrongPassword123!" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        using var login = await Client.PostAsJsonAsync(loginEndpoint, new { Email, Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = session.GetProperty("accessToken").GetString()!;
        AssertParentToken(accessToken);

        using var deniedRequest = new HttpRequestMessage(HttpMethod.Get, "/api/lessons");
        deniedRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var denied = await Client.SendAsync(deniedRequest);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, refreshEndpoint);
        if (native)
        {
            Assert.False(login.Headers.Contains("Set-Cookie"));
            refreshRequest.Content = JsonContent.Create(new { refreshToken = session.GetProperty("refreshToken").GetString() });
        }
        else
        {
            Assert.False(session.TryGetProperty("refreshToken", out _));
            refreshRequest.Headers.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        }
        using var refresh = await Client.SendAsync(refreshRequest);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var refreshedSession = await refresh.Content.ReadFromJsonAsync<JsonElement>();
        AssertParentToken(refreshedSession.GetProperty("accessToken").GetString()!);
    }

    [Theory]
    [InlineData("parent@example.com", "different-name", "Password123!", HttpStatusCode.Conflict)]
    [InlineData("different@example.com", "parent", "Password123!", HttpStatusCode.Conflict)]
    [InlineData("different@example.com", "different-name", "weak", HttpStatusCode.BadRequest)]
    public async Task Register_InvalidOrDuplicateAccount_DoesNotPersistAnotherAccount(
        string email, string userName, string password, HttpStatusCode expectedStatus)
    {
        using var first = await Client.PostAsJsonAsync(Endpoint, new { Email, Password, UserName = "parent" });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var rejected = await Client.PostAsJsonAsync(Endpoint, new { Email = email, Password = password, UserName = userName });
        Assert.Equal(expectedStatus, rejected.StatusCode);
        Assert.Equal(1, await ExecuteDbAsync(db => db.UserAccounts.CountAsync()));
        Assert.Equal(1, await ExecuteDbAsync(db => db.OutboxMessages.CountAsync()));
        Assert.Equal(1, await ExecuteDbAsync(db => db.EmailVerificationTokens.CountAsync()));
    }

    private static void AssertParentToken(string accessToken)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        var role = Assert.Single(jwt.Claims, claim => claim.Type == "role");
        Assert.Equal("Parent", role.Value);
    }
}
