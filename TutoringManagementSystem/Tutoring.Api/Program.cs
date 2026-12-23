using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using Serilog;
using Prometheus;
using Tutoring.Api;
using Tutoring.Api.Configuration;
using Tutoring.Infrastructure;
using Tutoring.Infrastructure.Persistence;
using Tutoring.Infrastructure.LiveKit;
using DotNetEnv;
using Tutoring.Api.Features.LiveLessons.Whiteboard;

var runMigrations = args.Contains("--migrate", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--migrate").ToArray());
var isLocal = builder.Environment.IsEnvironment("Local");

if (isLocal)
{
    Env.NoClobber().TraversePath().Load(Path.Combine(AppContext.BaseDirectory, ".env"));
    ((IConfigurationRoot)builder.Configuration).Reload();
}

// Explicit deployment mode: no HTTP host, authentication, or messaging workers.
if (runMigrations)
{
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DefaultConnection is required for migrations.");
    var options = new DbContextOptionsBuilder<TutoringDbContext>()
        .UseSqlServer(connectionString)
        .Options;
    await using var dbContext = new TutoringDbContext(options);
    await dbContext.Database.MigrateAsync();
    return;
}

builder.Services.AddSerilog((services, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console();
});
builder.Services.AddControllers();

const string expoDevelopmentCors = "ExpoDevelopment";
if (isLocal)
{
    builder.Services.AddOpenApi();
    builder.Services.AddCors(options =>
        options.AddPolicy(expoDevelopmentCors, policy =>
            policy.WithOrigins("http://localhost:8081", "http://127.0.0.1:8081")
                .WithMethods("GET", "POST", "PUT", "DELETE")
                .WithHeaders("Authorization", "Content-Type",
                "X-Requested-With", "X-SignalR-User-Agent")
                .WithExposedHeaders("Content-Disposition")
                .AllowCredentials()));
}

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpClient<ILiveKitRoomReader, LiveKitRoomReader>(client =>
    client.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddHttpClient<ILiveKitParticipantRemover, LiveKitParticipantRemover>(client =>
    client.Timeout = TimeSpan.FromSeconds(4));

if (!builder.Environment.IsEnvironment("IntegrationTests"))
{
    builder.Services.AddMessagingWorkers();
}

builder.Services.AddAuthenticationServices(builder.Configuration);

builder.Services.AddMediatR(config =>
    config.RegisterServicesFromAssembly(typeof(Program).Assembly));

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<WhiteboardConnections>();

var metricsEnabled = builder.Configuration.GetValue<bool>("Metrics:Enabled");
if (metricsEnabled)
{
    builder.Services.AddMetricServer(options =>
    {
        options.Port = builder.Configuration.GetValue<ushort>("Metrics:Port", 9091);
    });
}

var app = builder.Build();

app.Use(async (context, next) =>
{
    using (Serilog.Context.LogContext.PushProperty("TraceId", context.TraceIdentifier))
    {
        await next(context);
    }
});

app.UseRouting();
if (metricsEnabled)
{
    app.UseHttpMetrics();
}

app.UseExceptionHandler();

if (isLocal)
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.UseCors(expoDevelopmentCors);
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<LessonWhiteboardHub>(
    LessonWhiteboardHub.Route,
    options =>
    {
        options.CloseOnAuthenticationExpiration = true;
    });

app.Run();

public partial class Program { }

