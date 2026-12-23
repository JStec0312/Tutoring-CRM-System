using System.Net;
using System.Text;
using System.Text.Json;
using Google.Protobuf;
using LiveKitSdk = Livekit.Server.Sdk.Dotnet;
using Microsoft.Extensions.Options;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.LiveKit;

namespace Tutoring.UnitTest.LiveKit;

public sealed class LiveKitParticipantRemoverTests
{
    [Fact]
    public async Task RemovesOnlyTheDeletedIdentityFromAllLessonRoomsAndAcceptsMissingParticipants()
    {
        var requests = new List<(string Room, string Identity)>();
        using var handler = new StubHttpHandler(async request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("ListRooms"))
            {
                var rooms = new LiveKitSdk.ListRoomsResponse();
                rooms.Rooms.Add(new LiveKitSdk.Room { Name = "lesson-active" });
                rooms.Rooms.Add(new LiveKitSdk.Room { Name = "lesson-completed" });
                rooms.Rooms.Add(new LiveKitSdk.Room { Name = "unrelated" });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(rooms.ToByteArray())
                };
            }
            Assert.EndsWith("RemoveParticipant", request.RequestUri.AbsolutePath);
            var participant = LiveKitSdk.RoomParticipantIdentity.Parser.ParseFrom(await request.Content!.ReadAsByteArrayAsync());
            requests.Add((participant.Room, participant.Identity));
            if (requests.Count == 1)
            {
                return Json(HttpStatusCode.NotFound, """{"code":"not_found","msg":"participant does not exist"}""");
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
        });
        using var client = new HttpClient(handler);
        var remover = new LiveKitParticipantRemover(client, Options.Create(new LiveKitOptions
        {
            InternalUrl = "http://livekit.test", ApiKey = "test-key", ApiSecret = new string('s', 32)
        }));
        var accountId = UserAccountId.New();
        await remover.RemoveAccountAsync(accountId, CancellationToken.None);
        Assert.Equal(2, requests.Count);
        Assert.All(requests, request => Assert.Equal(accountId.Value.ToString("D"), request.Identity));
        Assert.Equal("lesson-active", requests[0].Room);
        Assert.Equal("lesson-completed", requests[1].Room);
    }

    [Fact]
    public async Task PropagatesServiceFailureSoOutboxCanRetry()
    {
        using var handler = new StubHttpHandler(_ => Task.FromResult(Json(HttpStatusCode.ServiceUnavailable,
            """{"code":"unavailable","msg":"offline"}""")));
        using var client = new HttpClient(handler);
        var remover = new LiveKitParticipantRemover(client, Options.Create(new LiveKitOptions
        {
            InternalUrl = "http://livekit.test", ApiKey = "test-key", ApiSecret = new string('s', 32)
        }));
        await Assert.ThrowsAsync<Livekit.Server.Sdk.Dotnet.TwirpException>(
            () => remover.RemoveAccountAsync(UserAccountId.New(), CancellationToken.None));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string content) => new(status)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };

    private sealed class StubHttpHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return send(request);
        }
    }
}
