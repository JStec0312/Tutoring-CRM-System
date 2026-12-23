using System.Net;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Tutoring.Api.Features.LiveLessons.GetLessonWhiteboard;
using Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.Authentication.Jwt;
using Tutoring.Infrastructure.Persistence;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.LiveLessons.SaveLessonWhiteboard;

[Collection(IntegrationTestCollection.Name)]
public sealed class SaveLessonWhiteboardTests(IntegrationTestFixture fixture)
    : LessonIntegrationTestBase(fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private const string FirstScene = """{"elements":[{"id":"shape-1","type":"rectangle","version":1}],"files":{}}""";
    private const string SecondScene = """{"elements":[{"id":"shape-1","type":"rectangle","version":2}],"files":{}}""";
    protected override DateTimeOffset AgreementCreatedAtUtc => Now.AddDays(-30);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Participant_CanCreateAndUpdateTheSharedWhiteboard(bool asTutor)
    {
        var context = await CreateContextAsync();
        var token = ParticipantToken(context, asTutor);
        using var factory = Fixture.WithTimeProvider(new FixedTimeProvider(Now));
        using var client = factory.CreateClient();

        using var created = await SaveAsync(client, context.LessonId, token, FirstScene, 0);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var first = (await created.Content.ReadFromJsonAsync<SaveLessonWhiteboardResponse>())!;
        Assert.Equal(context.LessonId, first.LessonId);
        Assert.Equal(1L, first.Version);
        Assert.Equal(Now, first.UpdatedAtUtc);

        using var updated = await SaveAsync(client, context.LessonId, token, SecondScene, first.Version);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var second = (await updated.Content.ReadFromJsonAsync<SaveLessonWhiteboardResponse>())!;
        Assert.Equal(2L, second.Version);
        Assert.Equal(Now, second.UpdatedAtUtc);

        var saved = await ReadSavedAsync();
        Assert.Equal(SecondScene, saved.SceneJson);
        Assert.Equal(2L, saved.Version);
        Assert.Equal(Now, saved.UpdatedAtUtc);

        using var readRequest = CreateAuthorizedRequest(HttpMethod.Get,
            $"/api/lessons/{context.LessonId}/whiteboard", ParticipantToken(context, !asTutor));
        using var read = await client.SendAsync(readRequest);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var shared = (await read.Content.ReadFromJsonAsync<GetLessonWhiteboardResponse>())!;
        Assert.Equal(SecondScene, shared.SceneJson);
        Assert.Equal(2L, shared.Version);
    }

    [Fact]
    public async Task SavedScene_IsBroadcastToJoinedParticipants_AndConflictIsNotBroadcast()
    {
        var context = await CreateContextAsync();
        using var factory = Fixture.WithTimeProvider(new FixedTimeProvider(Now));
        using var client = factory.CreateClient();
        using var socket = await JoinWhiteboardAsync(factory, context.StudentToken, context.LessonId);

        using var saved = await SaveAsync(client, context.LessonId, context.TutorToken, FirstScene, 0);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var notification = await ReceiveHubMessageAsync(socket);
        Assert.Equal("WhiteboardUpdated", notification.GetProperty("target").GetString());
        var update = notification.GetProperty("arguments")[0];
        Assert.Equal(context.LessonId, update.GetProperty("lessonId").GetGuid());
        Assert.Equal(FirstScene, update.GetProperty("sceneJson").GetString());
        Assert.Equal(1, update.GetProperty("version").GetInt64());
        Assert.Equal(FirstScene, (await ReadSavedAsync()).SceneJson);

        using var rejected = await SaveAsync(client, context.LessonId, context.TutorToken, SecondScene, 0);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await socket.ReceiveAsync(new byte[4096].AsMemory(), timeout.Token));
    }

    private static async Task<WebSocket> JoinWhiteboardAsync(
        WebApplicationFactory<Program> factory, string token, Guid lessonId)
    {
        var client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Authorization = $"Bearer {token}";
        var socket = await client.ConnectAsync(new Uri("ws://localhost/api/hubs/lesson-whiteboard"), CancellationToken.None);
        await SendHubMessageAsync(socket, """{"protocol":"json","version":1}""");
        await ReceiveHubMessageAsync(socket);
        await SendHubMessageAsync(socket, JsonSerializer.Serialize(new
        {
            type = 1,
            invocationId = "join",
            target = "JoinLesson",
            arguments = new object[] { lessonId }
        }));
        var joined = await ReceiveHubMessageAsync(socket);
        Assert.Equal(3, joined.GetProperty("type").GetInt32());
        Assert.False(joined.TryGetProperty("error", out _));
        return socket;
    }

    private static async Task SendHubMessageAsync(WebSocket socket, string message)
    {
        var bytes = Encoding.UTF8.GetBytes(message + "\u001e");
        await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private static async Task<JsonElement> ReceiveHubMessageAsync(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var stream = new MemoryStream();
        var buffer = new byte[4096];
        ValueWebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
            stream.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        var json = Encoding.UTF8.GetString(stream.ToArray()).TrimEnd('\u001e');
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    [Fact]
    public async Task EmptyScene_CanBeSaved()
    {
        var context = await CreateContextAsync();
        const string empty = """{"elements":[],"files":{}}""";

        using var response = await SaveAsync(Client, context.LessonId, context.StudentToken, empty, 0);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(empty, (await ReadSavedAsync()).SceneJson);
    }

    [Fact]
    public async Task ImageFilesAndDeletedElements_ArePreserved()
    {
        var context = await CreateContextAsync();
        const string scene = """{"elements":[{"id":"image-1","type":"image","version":1,"fileId":"file-1"},{"id":"removed","type":"image","version":3,"isDeleted":true}],"files":{"file-1":{"id":"file-1","mimeType":"image/png","dataURL":"data:image/png;base64,aW1hZ2U=","created":1}}}""";

        using var response = await SaveAsync(Client, context.LessonId, context.TutorToken, scene, 0);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(scene, (await ReadSavedAsync()).SceneJson);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task StaleOrFutureVersion_DoesNotOverwriteTheScene(long expectedVersion)
    {
        var context = await CreateContextAsync();
        await SeedWhiteboardAsync(context.LessonId);

        using var response = await SaveAsync(Client, context.LessonId, context.StudentToken, SecondScene, expectedVersion);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Lessons.WhiteboardVersionConflict");
        await AssertOriginalSceneAsync();
    }

    [Fact]
    public async Task FirstSave_RequiresVersionZero()
    {
        var context = await CreateContextAsync();

        using var response = await SaveAsync(Client, context.LessonId, context.TutorToken, FirstScene, 1);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Lessons.WhiteboardVersionConflict");
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1L)]
    public async Task MissingOrNegativeExpectedVersion_IsRejected(long? version)
    {
        var context = await CreateContextAsync();

        using var response = await SaveAsync(Client, context.LessonId, context.TutorToken, FirstScene, version);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Request.Invalid");
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("not-json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"elements\":[],\"files\":{},\"appState\":{}}")]
    [InlineData("{\"elements\":{},\"files\":{}}")]
    [InlineData("{\"elements\":[],\"files\":[]}")]
    [InlineData("{\"elements\":[null],\"files\":{}}")]
    [InlineData("{\"elements\":[{\"id\":\"x\",\"type\":\"text\",\"version\":\"1\"}],\"files\":{}}")]
    [InlineData("{\"elements\":[{\"id\":\"x\",\"type\":\"text\",\"version\":0}],\"files\":{}}")]
    [InlineData("{\"elements\":[{\"id\":\"x\",\"type\":\"text\",\"version\":1},{\"id\":\"x\",\"type\":\"text\",\"version\":2}],\"files\":{}}")]
    [InlineData("{\"elements\":[{\"id\":\"x\",\"type\":\"image\",\"version\":1,\"fileId\":\"missing\"}],\"files\":{}}")]
    [InlineData("{\"elements\":[],\"files\":{\"x\":null}}")]
    [InlineData("{\"elements\":[],\"files\":{\"x\":{\"id\":\"x\",\"mimeType\":\"image/png\",\"dataURL\":\"https://example.com/image.png\"}}}")]
    [InlineData("{\"elements\":[],\"files\":{\"x\":{\"id\":\"x\",\"mimeType\":\"image/png\",\"dataURL\":\"data:image/png;base64,invalid!\"}}}")]
    public async Task InvalidScene_IsRejectedWithoutChangingTheSavedScene(string? scene)
    {
        var context = await CreateContextAsync();
        await SeedWhiteboardAsync(context.LessonId);

        using var response = await SaveAsync(Client, context.LessonId, context.TutorToken, scene, 1);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Lessons.InvalidWhiteboardScene");
        await AssertOriginalSceneAsync();
    }

    [Fact]
    public async Task OversizedScene_IsRejectedWithoutCreatingARecord()
    {
        var context = await CreateContextAsync();
        var scene = new string('x', LessonWhiteboard.MaxSceneLength + 1);

        using var response = await SaveAsync(Client, context.LessonId, context.StudentToken, scene, 0);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Lessons.InvalidWhiteboardScene");
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    [Theory]
    [InlineData(LessonStatus.Scheduled, true)]
    [InlineData(LessonStatus.Scheduled, false)]
    [InlineData(LessonStatus.Completed, true)]
    [InlineData(LessonStatus.Completed, false)]
    [InlineData(LessonStatus.Cancelled, true)]
    [InlineData(LessonStatus.Cancelled, false)]
    [InlineData(LessonStatus.Missed, true)]
    [InlineData(LessonStatus.Missed, false)]
    public async Task InactiveLesson_RejectsWritesForBothParticipants(LessonStatus status, bool asTutor)
    {
        var context = await CreateContextAsync(status);
        await SeedWhiteboardAsync(context.LessonId);

        using var response = await SaveAsync(Client, context.LessonId, ParticipantToken(context, asTutor), SecondScene, 1);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "Lessons.WhiteboardReadOnly");
        await AssertOriginalSceneAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OutsiderAndMissingLesson_ReturnNotFoundWithoutWrites(bool outsiderIsTutor)
    {
        var context = await CreateContextAsync();
        await SeedWhiteboardAsync(context.LessonId);
        string token;
        if (outsiderIsTutor)
        {
            token = (await CreateTutorAsync("outsider@test.pl", "outsider")).AccessToken;
        }
        else
        {
            token = (await CreateStudentAsync("outsider@test.pl", "outsider")).AccessToken;
        }

        using var outsider = await SaveAsync(Client, context.LessonId, token, SecondScene, 1);
        using var missing = await SaveAsync(Client, Guid.NewGuid(), context.TutorToken, FirstScene, 0);

        await AssertProblemAsync(outsider, HttpStatusCode.NotFound, "Lessons.NotFoundForUser");
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "Lessons.NotFoundForUser");
        await AssertOriginalSceneAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentSavesWithTheSameVersion_HaveOneWinner(bool existingWhiteboard)
    {
        var context = await CreateContextAsync();
        long version = 0;
        if (existingWhiteboard)
        {
            await SeedWhiteboardAsync(context.LessonId);
            version = 1;
        }

        var responses = await Task.WhenAll(
            SaveAsync(Client, context.LessonId, context.TutorToken, FirstScene, version),
            SaveAsync(Client, context.LessonId, context.StudentToken, SecondScene, version));
        try
        {
            var winner = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            var loser = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
            await AssertProblemAsync(loser, HttpStatusCode.Conflict, "Lessons.WhiteboardVersionConflict");
            var result = (await winner.Content.ReadFromJsonAsync<SaveLessonWhiteboardResponse>())!;
            var saved = await ReadSavedAsync();
            Assert.Equal(version + 1, saved.Version);
            Assert.Equal(saved.Version, result.Version);
            Assert.Equal(1, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
            Assert.Contains(saved.SceneJson, new[] { FirstScene, SecondScene });
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    [Fact]
    public async Task CompletionCommittedDuringTheRequest_PreventsSaving()
    {
        var context = await CreateContextAsync();
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TutoringDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var lesson = await db.Lessons.SingleAsync(lesson => lesson.Id == new LessonId(context.LessonId));
        lesson.Complete(Now);
        await db.SaveChangesAsync();

        var pendingSave = SaveAsync(Client, context.LessonId, context.StudentToken, FirstScene, 0);
        await transaction.CommitAsync();
        using var response = await pendingSave;

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "Lessons.WhiteboardReadOnly");
        Assert.Equal(0, await ExecuteDbAsync(context => context.LessonWhiteboards.CountAsync()));
    }

    [Fact]
    public async Task AuthenticationAndParticipantRole_AreRequired()
    {
        var context = await CreateContextAsync();
        var accountId = new UserAccountId(Guid.Parse(new JsonWebToken(context.TutorToken).Subject));
        var account = await ExecuteDbAsync(db => db.UserAccounts.AsNoTracking().SingleAsync(account => account.Id == accountId));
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

        using var anonymous = await Client.PutAsJsonAsync($"/api/lessons/{context.LessonId}/whiteboard", new { sceneJson = FirstScene, expectedVersion = 0 });
        using var forbidden = await SaveAsync(Client, context.LessonId, token.Value, FirstScene, 0);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(0, await ExecuteDbAsync(db => db.LessonWhiteboards.CountAsync()));
    }

    private async Task<Context> CreateContextAsync(LessonStatus status = LessonStatus.InProgress)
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
                    var accountId = new UserAccountId(Guid.Parse(new JsonWebToken(tutor.AccessToken).Subject));
                    lesson.Cancel(LessonCancellationParty.Tutor, null, accountId, Now);
                    break;
            }
            await db.SaveChangesAsync();
        });
        return new Context(lessonId, tutor.AccessToken, student.AccessToken);
    }

    private async Task SeedWhiteboardAsync(Guid lessonId)
    {
        await ExecuteDbAsync(async db =>
        {
            var whiteboard = new LessonWhiteboard(new LessonId(lessonId), Now.AddMinutes(-2));
            whiteboard.UpdateScene(FirstScene, Now.AddMinutes(-1));
            db.LessonWhiteboards.Add(whiteboard);
            await db.SaveChangesAsync();
        });
    }

    private Task<LessonWhiteboard> ReadSavedAsync() =>
        ExecuteDbAsync(db => db.LessonWhiteboards.AsNoTracking().SingleAsync());

    private async Task AssertOriginalSceneAsync()
    {
        var saved = await ReadSavedAsync();
        Assert.Equal(FirstScene, saved.SceneJson);
        Assert.Equal(1L, saved.Version);
        Assert.Equal(Now.AddMinutes(-1), saved.UpdatedAtUtc);
    }

    private async Task<HttpResponseMessage> SaveAsync(HttpClient client, Guid lessonId, string token, string? scene, long? version)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/lessons/{lessonId}/whiteboard", token,
            new SaveLessonWhiteboardRequest(scene, version));
        return await client.SendAsync(request);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
    }

    private static string ParticipantToken(Context context, bool asTutor)
    {
        if (asTutor)
        {
            return context.TutorToken;
        }
        return context.StudentToken;
    }

    private sealed record Context(Guid LessonId, string TutorToken, string StudentToken);
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
