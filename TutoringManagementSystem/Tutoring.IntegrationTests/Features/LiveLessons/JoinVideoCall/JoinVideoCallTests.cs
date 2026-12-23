using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Tutoring.Api.Features.LiveLessons.JoinVideoCall;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Authentication.Jwt;
using Tutoring.Infrastructure.LiveKit;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.LiveLessons.JoinVideoCall;

[Collection(IntegrationTestCollection.Name)]
public sealed class JoinVideoCallTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    private const string ApiKey = "test-livekit-key";
    private const string ApiSecret = "test-livekit-secret-with-at-least-32-characters";
    private const string ServerUrl = "https://livekit.test";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    protected override DateTimeOffset AgreementCreatedAtUtc => Now.AddDays(-30);

    [Fact]
    public async Task ParticipantsReceiveRoomScopedSignedTokens_ForInProgressLesson()
    {
        var (tutor, student, agreementId) = await CreateContextAsync();
        var lessonId = await CreateLessonAsync(agreementId, Now.AddMinutes(-5), Now.AddMinutes(55));
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(lessonId));
            lesson.Start(Now);
            await db.SaveChangesAsync();
        });

        using var tutorResponse = await JoinAsync(client, lessonId, tutor.AccessToken);
        Assert.Equal(HttpStatusCode.OK, tutorResponse.StatusCode);
        var tutorCall = await tutorResponse.Content.ReadFromJsonAsync<JoinVideoCallResponse>();
        Assert.NotNull(tutorCall);
        AssertToken(tutorCall, tutor.AccessToken, lessonId);

        using var studentResponse = await JoinAsync(client, lessonId, student.AccessToken);
        Assert.Equal(HttpStatusCode.OK, studentResponse.StatusCode);
        var studentCall = await studentResponse.Content.ReadFromJsonAsync<JoinVideoCallResponse>();
        Assert.NotNull(studentCall);
        AssertToken(studentCall, student.AccessToken, lessonId);
        Assert.Equal(tutorCall.RoomName, studentCall.RoomName);
        Assert.NotEqual(tutorCall.AccessToken, studentCall.AccessToken);

        var status = await ExecuteDbAsync(db => db.Lessons
            .Where(item => item.Id == new LessonId(lessonId))
            .Select(item => item.Status)
            .SingleAsync());
        Assert.Equal(LessonStatus.InProgress, status);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(-5)]
    [InlineData(-60)]
    public async Task ScheduledLesson_ReturnsConflictRegardlessOfTime(int startOffsetMinutes)
    {
        var (tutor, _, agreementId) = await CreateContextAsync();
        var startsAt = Now.AddMinutes(startOffsetMinutes);
        var lessonId = await CreateLessonAsync(agreementId, startsAt, startsAt.AddMinutes(45));
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var response = await JoinAsync(client, lessonId, tutor.AccessToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertProblemCodeAsync(response, "Lessons.VideoCallUnavailable");
    }

    [Theory]
    [InlineData(LessonStatus.Cancelled)]
    [InlineData(LessonStatus.Completed)]
    [InlineData(LessonStatus.Missed)]
    public async Task FinalizedLesson_ReturnsConflict(LessonStatus status)
    {
        var (tutor, _, agreementId) = await CreateContextAsync();
        var lessonId = await CreateLessonAsync(agreementId, Now.AddMinutes(-20), Now.AddMinutes(-5));
        var accountId = new UserAccountId(Guid.Parse(new JsonWebToken(tutor.AccessToken).Subject));
        await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(lessonId));
            switch (status)
            {
                case LessonStatus.Cancelled:
                    lesson.Cancel(LessonCancellationParty.Tutor, null, accountId, Now);
                    break;
                case LessonStatus.Completed:
                    lesson.Complete(Now);
                    break;
                case LessonStatus.Missed:
                    lesson.MarkAsMissed(Now);
                    break;
            }
            await db.SaveChangesAsync();
        });
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var response = await JoinAsync(client, lessonId, tutor.AccessToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertProblemCodeAsync(response, "Lessons.VideoCallUnavailable");
        var persistedStatus = await ExecuteDbAsync(db => db.Lessons
            .Where(item => item.Id == new LessonId(lessonId))
            .Select(item => item.Status)
            .SingleAsync());
        Assert.Equal(status, persistedStatus);
    }

    [Fact]
    public async Task MissingAndOtherParticipantsLessons_ReturnNotFound()
    {
        var (tutor, _, agreementId) = await CreateContextAsync();
        var outsider = await CreateStudentAsync("outsider@test.pl", "outsider");
        var lessonId = await CreateLessonAsync(agreementId, Now.AddMinutes(-5), Now.AddMinutes(55));
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var missing = await JoinAsync(client, Guid.NewGuid(), tutor.AccessToken);
        using var inaccessible = await JoinAsync(client, lessonId, outsider.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inaccessible.StatusCode);
        await AssertProblemCodeAsync(missing, "Lessons.NotFoundForUser");
        await AssertProblemCodeAsync(inaccessible, "Lessons.NotFoundForUser");
    }

    [Fact]
    public async Task RequiresAuthenticationAndParticipantRole()
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "tutor");
        var accountId = new UserAccountId(Guid.Parse(new JsonWebToken(tutor.AccessToken).Subject));
        var account = await ExecuteDbAsync(db => db.UserAccounts.AsNoTracking().SingleAsync(user => user.Id == accountId));
        var administrator = new UserAccount(new Tutoring.Domain.Common.EmailAddress("administrator@test.pl"), account.PasswordHash, account.Profile, Now);
        administrator.AssignRole(UserRole.Administrator);
        administrator.Activate();
        await ExecuteDbAsync(async db =>
        {
            db.UserAccounts.Add(administrator);
            await db.SaveChangesAsync();
        });
        using var scope = Fixture.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>().Generate(administrator);

        using var anonymous = await Client.PostAsync($"/api/lessons/{Guid.NewGuid()}/video-call/join", null);
        using var forbidden = await JoinAsync(Client, Guid.NewGuid(), token.Value);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task InProgressLessonToken_UsesAccountIdAndProfileUserName()
    {
        var (tutor, student, agreementId) = await CreateContextAsync();
        var lessonId = await CreateLessonAsync(agreementId, Now.AddMinutes(-5), Now.AddMinutes(55));
        await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(lessonId));
            lesson.Start(Now);
            await db.SaveChangesAsync();
        });
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        foreach (var accountToken in new[] { tutor.AccessToken, student.AccessToken })
        {
            using var response = await JoinAsync(client, lessonId, accountToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var call = await response.Content.ReadFromJsonAsync<JoinVideoCallResponse>();
            Assert.NotNull(call);
            AssertToken(call, accountToken, lessonId);
            var accountId = new UserAccountId(Guid.Parse(new JsonWebToken(accountToken).Subject));
            var userName = await ExecuteDbAsync(db => db.UserAccounts
                .Where(account => account.Id == accountId)
                .Select(account => account.Profile.UserName)
                .SingleAsync());
            var jwt = new JsonWebToken(call.AccessToken);
            Assert.Equal(userName, jwt.GetClaim("name").Value);
        }
    }

    private async Task<(TestTutor Tutor, TestStudent Student, Guid AgreementId)> CreateContextAsync()
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "tutor");
        var student = await CreateStudentAsync("student@test.pl", "student");
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        return (tutor, student, agreementId);
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CreateFactory() =>
        Fixture.WithTimeProvider(new FixedTimeProvider(Now)).WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.Configure<LiveKitOptions>(options =>
            {
                options.ApiKey = ApiKey;
                options.ApiSecret = ApiSecret;
                options.PublicUrl = ServerUrl;
                options.TokenLifetimeMinutes = 5;
            })));

    private async Task<HttpResponseMessage> JoinAsync(HttpClient client, Guid lessonId, string token)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/lessons/{lessonId}/video-call/join", token);
        return await client.SendAsync(request);
    }

    private static void AssertToken(JoinVideoCallResponse response, string accountToken, Guid lessonId)
    {
        Assert.Equal(ServerUrl, response.ServerUrl);
        Assert.Equal($"lesson-{lessonId:N}", response.RoomName);
        Assert.Equal(Now.AddMinutes(5), response.ExpiresAtUtc);

        var handler = new JwtSecurityTokenHandler();
        handler.ValidateToken(response.AccessToken, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiSecret)),
            ValidateIssuer = true,
            ValidIssuer = ApiKey,
            ValidateAudience = false,
            ValidateLifetime = false
        }, out var validatedToken);
        var jwt = Assert.IsType<JwtSecurityToken>(validatedToken);
        var accountId = new UserAccountId(Guid.Parse(new JsonWebToken(accountToken).Subject));
        Assert.Equal(accountId.Value.ToString(), jwt.Subject);
        Assert.Equal(response.ExpiresAtUtc.ToUnixTimeSeconds(), jwt.Payload.Expiration);
        using var grant = JsonDocument.Parse(jwt.Payload["video"].ToString()!);
        Assert.True(grant.RootElement.GetProperty("roomJoin").GetBoolean());
        Assert.Equal(response.RoomName, grant.RootElement.GetProperty("room").GetString());
        Assert.True(grant.RootElement.GetProperty("canPublish").GetBoolean());
        Assert.True(grant.RootElement.GetProperty("canSubscribe").GetBoolean());
        Assert.True(grant.RootElement.GetProperty("canPublishData").GetBoolean());
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
