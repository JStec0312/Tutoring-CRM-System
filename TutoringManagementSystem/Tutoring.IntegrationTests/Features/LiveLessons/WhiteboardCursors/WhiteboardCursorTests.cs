using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Tutoring.Api.Features.LiveLessons.Whiteboard;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.LiveLessons.WhiteboardCursors;

[Collection(IntegrationTestCollection.Name)]
public sealed class WhiteboardCursorTests(IntegrationTestFixture fixture)
    : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc => DateTimeOffset.UnixEpoch;

    [Fact]
    public async Task JoinedConnectionRelaysCursorOnlyToPeersAndHidesItOnDisconnect()
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "tutor");
        var student = await CreateStudentAsync("student@test.pl", "student");
        var outsider = await CreateStudentAsync("outsider@test.pl", "outsider");
        var agreement = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var start = DateTimeOffset.UtcNow;
        var lesson = await CreateLessonAsync(agreement, start, start.AddHours(1));
        var otherLesson = await CreateLessonAsync(agreement, start.AddDays(1), start.AddDays(1).AddHours(1));

        await using var sender = Connect(tutor.AccessToken);
        await using var peer = Connect(student.AccessToken);
        await using var otherRoom = Connect(student.AccessToken);
        await using var denied = Connect(outsider.AccessToken);
        var moves = Channel.CreateUnbounded<JsonElement>();
        var hides = Channel.CreateUnbounded<string>();
        var unexpected = Channel.CreateUnbounded<JsonElement>();
        peer.On<JsonElement>("CursorMoved", value => { moves.Writer.TryWrite(value); });
        peer.On<string>("CursorHidden", value => { hides.Writer.TryWrite(value); });
        sender.On<JsonElement>("CursorMoved", value => { unexpected.Writer.TryWrite(value); });
        otherRoom.On<JsonElement>("CursorMoved", value => { unexpected.Writer.TryWrite(value); });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await Task.WhenAll(sender.StartAsync(ct), peer.StartAsync(ct), otherRoom.StartAsync(ct), denied.StartAsync(ct));
        await Assert.ThrowsAsync<HubException>(() => denied.InvokeAsync("JoinLesson", lesson, ct));
        await Assert.ThrowsAsync<HubException>(() => denied.InvokeAsync("HideCursor", ct));
        await Assert.ThrowsAsync<HubException>(() => denied.InvokeAsync("MoveCursor", 1, 2, ct));
        await sender.InvokeAsync("JoinLesson", lesson, ct);
        await peer.InvokeAsync("JoinLesson", lesson, ct);
        await otherRoom.InvokeAsync("JoinLesson", otherLesson, ct);
        await Assert.ThrowsAsync<HubException>(() => sender.InvokeAsync("JoinLesson", otherLesson, ct));

        var id = sender.ConnectionId;
        await sender.InvokeAsync("MoveCursor", -1.5, 42, ct);
        var move = await moves.Reader.ReadAsync(ct);
        Assert.Equal(id, move.GetProperty("participantId").GetString());
        Assert.Equal(-1.5, move.GetProperty("x").GetDouble());
        Assert.Equal(42, move.GetProperty("y").GetDouble());

        await sender.InvokeAsync("HideCursor", ct);
        Assert.Equal(id, await hides.Reader.ReadAsync(ct));
        await sender.InvokeAsync("MoveCursor", 0, 0, ct);
        await moves.Reader.ReadAsync(ct);
        await sender.StopAsync(ct);
        Assert.Equal(id, await hides.Reader.ReadAsync(ct));
        Assert.False(unexpected.Reader.TryRead(out _));
    }

    private HubConnection Connect(string token)
    {
        return new HubConnectionBuilder()
            .WithUrl(new Uri(Client.BaseAddress!, LessonWhiteboardHub.Route), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => Fixture.CreateServerHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }
}
