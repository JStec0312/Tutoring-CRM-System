using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tutoring.Infrastructure.Authentication.EmailVerification;
using Tutoring.Infrastructure.Authentication.Google;
using Tutoring.Infrastructure.LiveKit;
using Tutoring.Infrastructure.Authentication.Jwt;
using Tutoring.Infrastructure.Authentication.Passwords;
using Tutoring.Infrastructure.Authentication.RefreshTokens;
using Tutoring.Infrastructure.FileStorage;
using Tutoring.Infrastructure.Mailing;
using Tutoring.Infrastructure.Mailing.Handlers;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Messaging.Outbox;
using Tutoring.Infrastructure.Messaging.RabbitMq;
using Tutoring.Infrastructure.Persistence;
using Tutoring.Infrastructure.StudentInvitations;


namespace Tutoring.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.Configure<Tutoring.Infrastructure.Authentication.ParentalConsent.ParentalConsentOptions>(
            configuration.GetSection("ParentalConsent"));
        services.AddSingleton<IEmailEventHandler, ParentalConsentRequestedEmailHandler>();

        services.Configure<RabbitMqOptions>(
            configuration.GetSection(RabbitMqOptions.SectionName));

        services.Configure<OutboxOptions>(
            configuration.GetSection(OutboxOptions.SectionName));

        services.Configure<EmailVerificationOptions>(
            configuration.GetSection(
            EmailVerificationOptions.SectionName));

        services.Configure<PasswordResetOptions>(
            configuration.GetSection(
            PasswordResetOptions.SectionName));

        services.Configure<StudentInvitationOptions>(
            configuration.GetSection(StudentInvitationOptions.SectionName));


        //This method determines whether top use local or azure file storage
        services.AddFileStorage(configuration);
        services.Configure<LiveKitOptions>(
            configuration.GetSection(LiveKitOptions.SectionName));

        services.AddDbContext<TutoringDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("DefaultConnection")));
        services.AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.SectionName))
            .Validate(SmtpOptions.IsValid,
                "Invalid SMTP configuration. Check host, port, sender and TLS-protected credentials.")
            .ValidateOnStart();

        services.AddSingleton<IMailer, SmtpMailer>();
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IGoogleSignInTokenVerifier, GoogleSignInTokenVerifier>();
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IRefreshTokenGenerator, RefreshTokenGenerator>();
        services.AddScoped<IPasswordPolicyValidator, PasswordPolicyValidator>();
        services.AddScoped<IEmailVerificationTokenGenerator, EmailVerificationTokenGenerator>();
        services.AddScoped<IPasswordResetTokenGenerator, PasswordResetTokenGenerator>();
        services.AddScoped<IStudentInvitationTokenGenerator, StudentInvitationTokenGenerator>();
        services.AddOptions<MaterialUploadOptions>()
            .Bind(configuration.GetSection(MaterialUploadOptions.SectionName))
            .Validate(MaterialUploadOptions.IsValid, "Invalid material upload policy.")
            .ValidateOnStart();
        services.AddSingleton<IUploadedFileValidator, UploadedFileValidator>();
        services.AddSingleton<IEmailEventHandler,UserRegisteredEmailHandler>();
        services.AddSingleton<IEmailEventHandler, PasswordResetRequestedEmailHandler>();
        services.AddSingleton<IEmailEventHandler, StudentInvitationCreatedEmailHandler>();
        services.AddSingleton<IEmailEventHandler, ParentInvitationCreatedEmailHandler>();

        services.AddSingleton<EmailEventDispatcher>();
        services.AddSingleton<ILiveKitTokenGenerator, LiveKitTokenGenerator>();
        services.AddSingleton<IPublisher, RabbitMqPublisher>();

        return services;
    }

    public static IServiceCollection AddMessagingWorkers(
        this IServiceCollection services)
    {
        services.AddHostedService<OutboxProcessor>();
        services.AddHostedService<EmailConsumer>();

        return services;
    }

}
