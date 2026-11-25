using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Tutoring.Api.Features.LiveLessons.GetVideoCallPresence;
using Tutoring.Domain.Lessons;
using Tutoring.Infrastructure.LiveKit;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.LiveLessons.GetVideoCallPresence;

[Collection(IntegrationTestCollection.Name)]
public sealed class GetVideoCallPresenceTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc => DateTimeOffset.UtcNow.AddDays(-30);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsTheAssignedCounterpartAndExcludesTheCaller(bool tutor)
    {
        var context = await CreateContextAsync();
        var rooms = new StubRooms();
        using var factory = CreateFactory(rooms);
        using var client = factory.CreateClient();
        string token;
        string ownIdentity;
        string otherIdentity;
        if (tutor) {
            token = context.TutorToken; ownIdentity = context.TutorIdentity; otherIdentity = context.StudentIdentity;
        } else {
            token = context.StudentToken; ownIdentity = context.StudentIdentity; otherIdentity = context.TutorIdentity;
        }
        rooms.Identities = [ownIdentity, Guid.NewGuid().ToString()];
        using var empty = await GetAsync(client, context.LessonId, token);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.False((await empty.Content.ReadFromJsonAsync<GetVideoCallPresenceResponse>())!.IsSomeoneWaiting);
        rooms.Identities = [ownIdentity, otherIdentity];
        using var waiting = await GetAsync(client, context.LessonId, token);
        Assert.True((await waiting.Content.ReadFromJsonAsync<GetVideoCallPresenceResponse>())!.IsSomeoneWaiting);
        Assert.Equal($"lesson-{context.LessonId:N}", rooms.LastRoom);
    }

    [Fact]
    public async Task MissingAndInaccessibleLessonsDoNotContactLiveKit()
    {
        var context = await CreateContextAsync();
        var stranger = await CreateTutorAsync("stranger@test.pl", "stranger");
        var rooms = new StubRooms();
        using var factory = CreateFactory(rooms);
        using var client = factory.CreateClient();
        using var missing = await GetAsync(client, Guid.NewGuid(), context.TutorToken);
        using var inaccessible = await GetAsync(client, context.LessonId, stranger.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inaccessible.StatusCode);
        Assert.Null(rooms.LastRoom);
    }

    [Fact]
    public async Task ScheduledLessonsAreUnavailable()
    {
        var context = await CreateContextAsync(false);
        var rooms = new StubRooms();
        using var factory = CreateFactory(rooms);
        using var client = factory.CreateClient();
        using var response = await GetAsync(client, context.LessonId, context.TutorToken);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Null(rooms.LastRoom);
    }

    [Fact]
    public async Task LiveKitFailureReturnsServiceUnavailable()
    {
        var context = await CreateContextAsync();
        var rooms = new StubRooms { Failure = new LiveKitUnavailableException(new HttpRequestException("offline")) };
        using var factory = CreateFactory(rooms);
        using var client = factory.CreateClient();
        using var response = await GetAsync(client, context.LessonId, context.TutorToken);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("Lessons.VideoCallPresenceUnavailable", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RequiresAuthentication()
    {
        using var response = await Client.GetAsync($"/api/lessons/{Guid.NewGuid()}/video-call/presence");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<Context> CreateContextAsync(bool start = true)
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "tutor");
        var student = await CreateStudentAsync("student@test.pl", "student");
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var now = DateTimeOffset.UtcNow;
        var lessonId = await CreateLessonAsync(agreementId, now.AddMinutes(-5), now.AddMinutes(55));
        if (start) await ExecuteDbAsync(async db => {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(lessonId));
            lesson.Start(now);
            await db.SaveChangesAsync();
        });
        return new Context(lessonId, tutor.AccessToken, student.AccessToken,
            new JsonWebToken(tutor.AccessToken).Subject, new JsonWebToken(student.AccessToken).Subject);
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CreateFactory(StubRooms rooms) =>
        Fixture.WithTimeProvider(TimeProvider.System).WithWebHostBuilder(builder => builder.ConfigureServices(services => {
            services.RemoveAll<ILiveKitRoomReader>();
            services.AddSingleton<ILiveKitRoomReader>(rooms);
        }));

    private async Task<HttpResponseMessage> GetAsync(HttpClient client, Guid lessonId, string token)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, $"/api/lessons/{lessonId}/video-call/presence", token);
        return await client.SendAsync(request);
    }

    private sealed record Context(Guid LessonId, string TutorToken, string StudentToken, string TutorIdentity, string StudentIdentity);
    private sealed class StubRooms : ILiveKitRoomReader
    {
        public IReadOnlyList<string> Identities { get; set; } = [];
        public string? LastRoom { get; private set; }
        public Exception? Failure { get; init; }
        public Task<IReadOnlyList<string>> GetActiveParticipantIdentitiesAsync(string roomName, CancellationToken cancellationToken)
        {
            LastRoom = roomName;
            if (Failure is not null) throw Failure;
            return Task.FromResult(Identities);
        }
    }
}
