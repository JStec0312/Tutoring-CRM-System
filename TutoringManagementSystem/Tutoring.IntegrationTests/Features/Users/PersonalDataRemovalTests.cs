using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tutoring.Infrastructure.Persistence;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Users;

[Collection(IntegrationTestCollection.Name)]
public sealed class PersonalDataRemovalTests(IntegrationTestFixture fixture) : IntegrationTestBase(fixture)
{
    [Theory]
    [InlineData("student")]
    [InlineData("tutor")]
    public async Task Registration_IgnoresRetiredFieldsAndDoesNotIncludeThemInEmails(string role)
    {
        const string email = "privacy@test.pl";
        const string password = "Password123!";
        using var registration = await Client.PostAsJsonAsync($"/api/auth/register/{role}", new
        {
            Email = email,
            Password = password,
            UserName = "privacy-user",
            Is16OrOlder = true,
            FirstName = "Retired first name",
            LastName = "Retired last name",
            PhoneNumber = "+48123456789"
        });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        await ConfirmEmailAsync(await GetVerificationTokenAsync(email));
        var accessToken = (await LoginAsync(email, password)).Login.AccessToken;

        using var request = CreateAuthorizedRequest(HttpMethod.Get, "/api/users/me/profile", accessToken);
        using var response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var profile = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("privacy-user", profile.RootElement.GetProperty("userName").GetString());
        Assert.Single(profile.RootElement.EnumerateObject());

        using var reset = await Client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
        Assert.True(reset.IsSuccessStatusCode, await reset.Content.ReadAsStringAsync());
        var payloads = await ExecuteDbAsync(db => db.OutboxMessages.Select(message => message.Payload).ToListAsync());
        Assert.Equal(2, payloads.Count);
        foreach (var payload in payloads)
        {
            using var json = JsonDocument.Parse(payload);
            Assert.False(json.RootElement.TryGetProperty("FirstName", out _));
            Assert.False(json.RootElement.TryGetProperty("LastName", out _));
            Assert.False(json.RootElement.TryGetProperty("PhoneNumber", out _));
        }
    }

    [Fact]
    public async Task Migration_RemovesStoredDetailsAndKeepsQueuedEmailTokens()
    {
        await RegisterAndConfirmStudentAsync("migration@test.pl", "Password123!");
        var originalMessage = await ExecuteDbAsync(db => db.OutboxMessages.AsNoTracking().SingleAsync());
        var options = new DbContextOptionsBuilder<TutoringDbContext>()
            .UseSqlServer(Fixture.MigrationConnectionString).Options;
        await using var db = new TutoringDbContext(options);
        var migrator = db.GetService<IMigrator>();
        try
        {
            await migrator.MigrateAsync("20261127154451_AddLessonWhiteboards");
            const string resetPayload = """
                {"UserId":"00000000-0000-0000-0000-000000000001","Email":"migration@test.pl","FirstName":"Old first name","ResetToken":"keep-reset-token"}
                """;
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE [UserAccounts]
                SET [FirstName] = N'Old first name', [LastName] = N'Old last name', [PhoneNumber] = N'123456789';
                UPDATE [messaging].[OutboxMessages]
                SET [Payload] = JSON_MODIFY([Payload], '$.FirstName', N'Old first name');
                INSERT INTO [messaging].[OutboxMessages] ([Id], [Type], [Payload], [OccurredAtUtc], [RetryCount])
                VALUES (NEWID(), 'auth.password-reset-requested.v1', {0}, SYSDATETIMEOFFSET(), 0);
                """, resetPayload);
            await migrator.MigrateAsync();

            var retiredColumnCount = await db.Database.SqlQueryRaw<int>("""
                SELECT COUNT(*) AS [Value] FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_NAME = 'UserAccounts' AND COLUMN_NAME IN ('FirstName', 'LastName', 'PhoneNumber')
                """).SingleAsync();
            Assert.Equal(0, retiredColumnCount);
            Assert.Equal("migration", (await db.UserAccounts.SingleAsync()).Profile.UserName);
            var registration = await db.OutboxMessages.SingleAsync(message => message.Id == originalMessage.Id);
            Assert.Equal(originalMessage.Payload, registration.Payload);
            var reset = await db.OutboxMessages.SingleAsync(message => message.Type == "auth.password-reset-requested.v1");
            using var json = JsonDocument.Parse(reset.Payload);
            Assert.False(json.RootElement.TryGetProperty("FirstName", out _));
            Assert.Equal("keep-reset-token", json.RootElement.GetProperty("ResetToken").GetString());
        }
        finally
        {
            await migrator.MigrateAsync();
        }
    }
}
