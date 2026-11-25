using System.Net;
using System.Net.Http.Headers;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure.LiveKit;
using LiveKitSdk = Livekit.Server.Sdk.Dotnet;

namespace Tutoring.UnitTest.LiveKit;

public sealed class LiveKitRoomReaderTests
{
    [Fact]
    public async Task ReturnsOnlyActiveIdentitiesAndUsesTheInternalHttpEndpoint()
    {
        var response = new LiveKitSdk.ListParticipantsResponse();
        response.Participants.Add(new LiveKitSdk.ParticipantInfo { Identity = "waiting-user", State = LiveKitSdk.ParticipantInfo.Types.State.Active });
        response.Participants.Add(new LiveKitSdk.ParticipantInfo { Identity = "joining-user", State = LiveKitSdk.ParticipantInfo.Types.State.Joining });
        response.Participants.Add(new LiveKitSdk.ParticipantInfo { Identity = "gone-user", State = LiveKitSdk.ParticipantInfo.Types.State.Disconnected });
        var transport = new StubTransport(_ => new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new ByteArrayContent(response.ToByteArray())
        });
        using var client = new HttpClient(transport);
        var reader = CreateReader(client);
        var identities = await reader.GetActiveParticipantIdentitiesAsync("lesson-test", CancellationToken.None);
        Assert.Equal(new[] { "waiting-user" }, identities);
        Assert.Equal("livekit", transport.Uri!.Host);
        Assert.Equal("http", transport.Uri.Scheme);
        Assert.EndsWith("/ListParticipants", transport.Uri.AbsolutePath);
    }

    [Fact]
    public async Task MissingRoomIsEmpty()
    {
        using var client = new HttpClient(new StubTransport(_ => new HttpResponseMessage(HttpStatusCode.NotFound) {
            Content = new StringContent("""{"code":"not_found","msg":"room not found"}""")
        }));
        var identities = await CreateReader(client).GetActiveParticipantIdentitiesAsync("missing", CancellationToken.None);
        Assert.Empty(identities);
    }

    [Fact]
    public async Task ServerFailureIsNotReportedAsAnEmptyRoom()
    {
        using var client = new HttpClient(new StubTransport(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) {
            Content = new StringContent("""{"code":"unavailable","msg":"try later"}""")
        }));
        await Assert.ThrowsAsync<LiveKitUnavailableException>(() =>
            CreateReader(client).GetActiveParticipantIdentitiesAsync("room", CancellationToken.None));
    }

    [Fact]
    public async Task CancelledRequestsDoNotContactLiveKit()
    {
        var transport = new StubTransport(_ => throw new InvalidOperationException("Must not send"));
        using var client = new HttpClient(transport);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateReader(client).GetActiveParticipantIdentitiesAsync("room", cancellation.Token));
        Assert.Null(transport.Uri);
    }

    private static LiveKitRoomReader CreateReader(HttpClient client) => new(client, Options.Create(new LiveKitOptions {
        ApiKey = "test-key", ApiSecret = "test-secret-with-at-least-thirty-two-characters",
        InternalUrl = "http://livekit:7880", PublicUrl = "ws://192.168.18.171:7880",
    }));

    private sealed class StubTransport(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            return Task.FromResult(respond(request));
        }
    }
}
