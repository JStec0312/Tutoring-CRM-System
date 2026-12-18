using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Users.UpdateProfile;

[Collection(IntegrationTestCollection.Name)]
public sealed class UpdateProfileTests(
    IntegrationTestFixture fixture)
    : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task UpdateProfile_WithoutAuthentication_ShouldReturnUnauthorized()
    {
        var response = await Client.PutAsJsonAsync(
            "/api/users/me/profile",
            new
            {
                UserName = "updated-user",
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UpdateProfile_WithValidData_ShouldReturnNoContentAndPersistProfile()
    {
        const string email = "student@test.pl";
        const string password = "Password123!";

        await RegisterAndConfirmStudentAsync(email, password);
        var accessToken = (await LoginAsync(email, password)).Login.AccessToken;

        var response = await SendUpdateProfileAsync(
            accessToken,
            new
            {
                UserName = "updated-user",
            });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var account = await ExecuteDbAsync(dbContext =>
            dbContext.UserAccounts
                .AsNoTracking()
                .SingleAsync(account => account.Email.Value == email));

        Assert.Equal("updated-user", account.Profile.UserName);
    }

    [Fact]
    public async Task UpdateProfile_WithExistingUserName_ShouldReturnConflict()
    {
        const string password = "Password123!";
        await RegisterAndConfirmStudentAsync("first@test.pl", password);
        await RegisterAndConfirmStudentAsync("second@test.pl", password);

        var accessToken = (await LoginAsync("second@test.pl", password)).Login.AccessToken;

        var response = await SendUpdateProfileAsync(
            accessToken,
            new
            {
                UserName = "first",
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendUpdateProfileAsync(
        string accessToken,
        object request)
    {
        using var httpRequest = CreateAuthorizedRequest(
            HttpMethod.Put,
            "/api/users/me/profile",
            accessToken,
            request);

        return await Client.SendAsync(httpRequest);
    }
}
