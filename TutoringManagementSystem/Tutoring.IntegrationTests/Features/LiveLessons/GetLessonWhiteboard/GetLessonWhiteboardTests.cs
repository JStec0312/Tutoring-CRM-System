using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Tutoring.Api.Features.LiveLessons.GetLessonWhiteboard;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Authentication.Jwt;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.LiveLessons.GetLessonWhiteboard;

[Collection(IntegrationTestCollection.Name)]
public sealed class GetLessonWhiteboardTests(IntegrationTestFixture fixture)
    : LessonIntegrationTestBase(fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private const string SavedScene = """{"elements":[{"id":"rectangle-1","type":"rectangle","version":2}],"files":{}}""";

    protected override DateTimeOffset AgreementCreatedAtUtc => Now.AddDays(-30);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingWhiteboard_ReturnsEmptySceneWithoutCreatingARecord(bool asTutor)
    {
        var context = await CreateContextAsync(LessonStatus.InProgress);
        using var response = await GetAsync(context.LessonId, ParticipantToken(context, asTutor));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var whiteboard = (await response.Content.ReadFromJsonAsync<GetLessonWhiteboardResponse>())!;
        Assert.Equal(context.LessonId, whiteboard.LessonId);
        Assert.Equal("""{"elements":[],"files":{}}""", whiteboard.SceneJson);
        Assert.Equal(0L, whiteboard.Version);
        Assert.True(whiteboard.CanEdit);
        Assert.Null(whiteboard.UpdatedAtUtc);
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Theory]
    [InlineData(LessonStatus.InProgress, true, true)]
    [InlineData(LessonStatus.InProgress, false, true)]
    [InlineData(LessonStatus.Completed, true, false)]
    [InlineData(LessonStatus.Completed, false, false)]
    [InlineData(LessonStatus.Scheduled, true, false)]
    [InlineData(LessonStatus.Scheduled, false, false)]
    [InlineData(LessonStatus.Cancelled, true, false)]
    [InlineData(LessonStatus.Cancelled, false, false)]
    [InlineData(LessonStatus.Missed, true, false)]
    [InlineData(LessonStatus.Missed, false, false)]
    public async Task SavedWhiteboard_IsSharedByParticipantsAndOnlyInProgressIsEditable(
        LessonStatus status,
        bool asTutor,
        bool canEdit)
    {
        var context = await CreateContextAsync(status);
        await SaveWhiteboardAsync(context.LessonId);

        using var response = await GetAsync(context.LessonId, ParticipantToken(context, asTutor));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var whiteboard = (await response.Content.ReadFromJsonAsync<GetLessonWhiteboardResponse>())!;
        Assert.Equal(context.LessonId, whiteboard.LessonId);
        Assert.Equal(SavedScene, whiteboard.SceneJson);
        Assert.Equal(1L, whiteboard.Version);
        Assert.Equal(canEdit, whiteboard.CanEdit);
        Assert.Equal(Now.AddMinutes(-1), whiteboard.UpdatedAtUtc);

        var saved = await ExecuteDbAsync(db => db.LessonWhiteboards.AsNoTracking().SingleAsync());
        Assert.Equal(SavedScene, saved.SceneJson);
        Assert.Equal(1L, saved.Version);
        Assert.Equal(Now.AddMinutes(-1), saved.UpdatedAtUtc);
    }

    [Fact]
    public async Task CompletedLessonWithoutWhiteboard_ReturnsEmptyReadOnlyScene()
    {
        var context = await CreateContextAsync(LessonStatus.Completed);

        using var response = await GetAsync(context.LessonId, context.StudentToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var whiteboard = (await response.Content.ReadFromJsonAsync<GetLessonWhiteboardResponse>())!;
        Assert.False(whiteboard.CanEdit);
        Assert.Equal(0L, whiteboard.Version);
        Assert.Null(whiteboard.UpdatedAtUtc);
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Fact]
    public async Task ReadsOnlyTheRequestedLessonsWhiteboard()
    {
        var context = await CreateContextAsync(LessonStatus.InProgress);
        var otherLessonId = await CreateLessonAsync(context.AgreementId, Now.AddDays(1), Now.AddDays(1).AddHours(1));
        await SaveWhiteboardAsync(otherLessonId);

        using var response = await GetAsync(context.LessonId, context.TutorToken);

        var whiteboard = (await response.Content.ReadFromJsonAsync<GetLessonWhiteboardResponse>())!;
        Assert.Equal("""{"elements":[],"files":{}}""", whiteboard.SceneJson);
        Assert.Equal(0L, whiteboard.Version);
        Assert.Equal(1, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingOrAnotherParticipantsLesson_ReturnsTheSameNotFound(bool outsiderIsTutor)
    {
        var context = await CreateContextAsync(LessonStatus.InProgress);
        await SaveWhiteboardAsync(context.LessonId);
        string outsiderToken;
        if (outsiderIsTutor)
        {
            outsiderToken = (await CreateTutorAsync("outsider@test.pl", "outsider")).AccessToken;
        }
        else
        {
            outsiderToken = (await CreateStudentAsync("outsider@test.pl", "outsider")).AccessToken;
        }

        using var inaccessible = await GetAsync(context.LessonId, outsiderToken);
        using var missing = await GetAsync(Guid.NewGuid(), context.TutorToken);

        await AssertNotFoundAsync(inaccessible);
        await AssertNotFoundAsync(missing);
        var saved = await ExecuteDbAsync(db => db.LessonWhiteboards.AsNoTracking().SingleAsync());
        Assert.Equal(SavedScene, saved.SceneJson);
        Assert.Equal(1L, saved.Version);
    }

    [Fact]
    public async Task RequiresAuthentication()
    {
        using var response = await Client.GetAsync($"/api/lessons/{Guid.NewGuid()}/whiteboard");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Fact]
    public async Task AdministratorWithoutParticipantRole_IsForbidden()
    {
        var context = await CreateContextAsync(LessonStatus.InProgress);
        var accountId = new UserAccountId(Guid.Parse(new JsonWebToken(context.TutorToken).Subject));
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

        using var response = await GetAsync(context.LessonId, token.Value);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Fact]
    public async Task InvalidLessonId_DoesNotMatchTheRoute()
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "tutor");
        using var request = CreateAuthorizedRequest(HttpMethod.Get, "/api/lessons/not-a-guid/whiteboard", tutor.AccessToken);

        using var response = await Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<Context> CreateContextAsync(LessonStatus status)
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "tutor");
        var student = await CreateStudentAsync("student@test.pl", "student");
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var lessonId = await CreateLessonAsync(agreementId, Now.AddHours(-2), Now.AddHours(-1));
        await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(lessonId));
            switch (status)
            {
                case LessonStatus.InProgress:
                    lesson.Start(Now.AddHours(-2));
                    break;
                case LessonStatus.Completed:
                    lesson.Complete(Now);
                    break;
                case LessonStatus.Missed:
                    lesson.MarkAsMissed(Now);
                    break;
                case LessonStatus.Cancelled:
                    var tutorId = new UserAccountId(Guid.Parse(new JsonWebToken(tutor.AccessToken).Subject));
                    lesson.Cancel(LessonCancellationParty.Tutor, null, tutorId, Now);
                    break;
            }
            await db.SaveChangesAsync();
        });
        return new Context(lessonId, agreementId, tutor.AccessToken, student.AccessToken);
    }

    private async Task SaveWhiteboardAsync(Guid lessonId)
    {
        await ExecuteDbAsync(async db =>
        {
            var whiteboard = new LessonWhiteboard(new LessonId(lessonId), Now.AddMinutes(-2));
            whiteboard.UpdateScene(SavedScene, Now.AddMinutes(-1));
            db.LessonWhiteboards.Add(whiteboard);
            await db.SaveChangesAsync();
        });
    }

    private async Task<HttpResponseMessage> GetAsync(Guid lessonId, string token)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, $"/api/lessons/{lessonId}/whiteboard", token);
        return await Client.SendAsync(request);
    }

    private static async Task AssertNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Lessons.NotFoundForUser", body.RootElement.GetProperty("code").GetString());
        Assert.DoesNotContain("rectangle-1", body.RootElement.ToString());
    }

    private static string ParticipantToken(Context context, bool asTutor)
    {
        if (asTutor)
        {
            return context.TutorToken;
        }
        return context.StudentToken;
    }

    private sealed record Context(Guid LessonId, Guid AgreementId, string TutorToken, string StudentToken);
}
