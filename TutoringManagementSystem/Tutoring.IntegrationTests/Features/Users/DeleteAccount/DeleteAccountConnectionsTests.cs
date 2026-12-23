using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tutoring.Api.Features.LiveLessons.Whiteboard;
using Tutoring.Api.Features.Users.DeleteAccount;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.LiveKit;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Messaging.Outbox;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Users.DeleteAccount;

[Collection(IntegrationTestCollection.Name)]
public sealed class DeleteAccountConnectionsTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc => DateTimeOffset.UtcNow.AddDays(-1);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_AbortsEveryWhiteboardConnectionOfTheAccountAndRemovesVideoParticipant(bool deleteTutor)
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "Tutor");
        var student = await CreateStudentAsync("student@test.pl", "Student");
        var agreement = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var lesson = await CreateLessonAsync(agreement, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1));
        var deletedToken = student.AccessToken;
        var remainingToken = tutor.AccessToken;
        var deletedEmail = "student@test.pl";
        if (deleteTutor)
        {
            deletedToken = tutor.AccessToken;
            remainingToken = student.AccessToken;
            deletedEmail = tutor.Email;
        }
        var accountId = await ExecuteDbAsync(db => db.UserAccounts.Where(user => user.Email.Value == deletedEmail)
            .Select(user => user.Id).SingleAsync());
        var remover = new StubRemover();
        using var factory = WithRemover(remover);
        using var client = factory.CreateClient();
        await using var first = Connect(factory, client, deletedToken);
        await using var second = Connect(factory, client, deletedToken);
        await using var otherParticipant = Connect(factory, client, remainingToken);
        var firstClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Closed += _ => { firstClosed.TrySetResult(); return Task.CompletedTask; };
        second.Closed += _ => { secondClosed.TrySetResult(); return Task.CompletedTask; };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Task.WhenAll(first.StartAsync(timeout.Token), second.StartAsync(timeout.Token), otherParticipant.StartAsync(timeout.Token));
        await first.InvokeAsync("JoinLesson", lesson, timeout.Token);
        await second.InvokeAsync("JoinLesson", lesson, timeout.Token);
        await otherParticipant.InvokeAsync("JoinLesson", lesson, timeout.Token);

        using var request = CreateAuthorizedRequest(HttpMethod.Delete, "/api/users/me", deletedToken);
        request.Content = JsonContent.Create(new DeleteAccountRequest(true));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request, timeout.Token)).StatusCode);
        await Task.WhenAll(firstClosed.Task, secondClosed.Task).WaitAsync(timeout.Token);
        Assert.Equal(HubConnectionState.Disconnected, first.State);
        Assert.Equal(HubConnectionState.Disconnected, second.State);
        Assert.Equal(HubConnectionState.Connected, otherParticipant.State);
        await otherParticipant.InvokeAsync("MoveCursor", 1, 2, timeout.Token);
        Assert.Equal(accountId, Assert.Single(remover.Calls));

        await using var reconnect = Connect(factory, client, deletedToken);
        await Assert.ThrowsAnyAsync<Exception>(() => reconnect.StartAsync(timeout.Token));
        Assert.True(await ExecuteDbAsync(db => db.OutboxMessages.AnyAsync(message =>
            message.Type == AccountVideoDisconnect.MessageType && message.Payload == accountId.Value.ToString("D"))));
    }

    [Fact]
    public async Task Delete_WhenLiveKitIsUnavailable_CommitsDeletionAndOutboxRetriesDisconnection()
    {
        var student = await CreateStudentAsync("student@test.pl", "Student");
        var remover = new StubRemover { Unavailable = true };
        using var factory = WithRemover(remover);
        using var client = factory.CreateClient();
        using var request = CreateAuthorizedRequest(HttpMethod.Delete, "/api/users/me", student.AccessToken);
        request.Content = JsonContent.Create(new DeleteAccountRequest(true));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
        Assert.Equal(AccountStatus.Deleted, await ExecuteDbAsync(db => db.UserAccounts.Select(user => user.Status).SingleAsync()));
        var messageId = await ExecuteDbAsync(db => db.OutboxMessages.Where(message =>
            message.Type == AccountVideoDisconnect.MessageType && message.ProcessedAtUtc == null).Select(message => message.Id).SingleAsync());

        remover.Unavailable = false;
        using var processor = new OutboxProcessor(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new NoOpPublisher(), TimeProvider.System, NullLogger<OutboxProcessor>.Instance,
            Options.Create(new OutboxOptions { ProcessingIntervalSeconds = 1 }));
        await processor.StartAsync(CancellationToken.None);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!await ExecuteDbAsync(db => db.OutboxMessages.AnyAsync(message =>
                       message.Id == messageId && message.ProcessedAtUtc != null)))
            {
                await Task.Delay(50, timeout.Token);
            }
        }
        finally
        {
            await processor.StopAsync(CancellationToken.None);
        }
        Assert.True(remover.Calls.Count >= 2);
        Assert.All(remover.Calls, account => Assert.Equal(remover.Calls[0], account));
    }

    private WebApplicationFactory<Program> WithRemover(StubRemover remover)
    {
        return Fixture.WithTimeProvider(TimeProvider.System).WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<ILiveKitParticipantRemover>();
            services.AddSingleton<ILiveKitParticipantRemover>(remover);
        }));
    }

    private static HubConnection Connect(WebApplicationFactory<Program> factory, HttpClient client, string token)
    {
        return new HubConnectionBuilder().WithUrl(new Uri(client.BaseAddress!, LessonWhiteboardHub.Route), options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
            options.AccessTokenProvider = () => Task.FromResult<string?>(token);
        }).Build();
    }

    private sealed class StubRemover : ILiveKitParticipantRemover
    {
        public bool Unavailable { get; set; }
        public List<UserAccountId> Calls { get; } = [];

        public Task RemoveAccountAsync(UserAccountId accountId, CancellationToken cancellationToken)
        {
            Calls.Add(accountId);
            if (Unavailable)
            {
                throw new HttpRequestException("LiveKit unavailable");
            }
            return Task.CompletedTask;
        }
    }

    private sealed class NoOpPublisher : IPublisher
    {
        public Task PublishAsync(Guid messageId, string type, string payload, CancellationToken cancellationToken)
        {
            Assert.NotEqual(AccountVideoDisconnect.MessageType, type);
            return Task.CompletedTask;
        }
    }
}
