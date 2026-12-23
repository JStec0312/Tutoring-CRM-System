using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Tutoring.Api.Features.Auth.Login;
using Tutoring.Api.Features.LiveLessons.Whiteboard;
using Tutoring.Infrastructure.Authentication.Jwt;
using Tutoring.Infrastructure.Authentication.Passwords;
using Tutoring.Infrastructure.Authentication.RefreshTokens;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Configuration;


public static class AuthenticationExtensions
{
    public static IServiceCollection AddAuthenticationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // JWT options (key and expiration) are configured in appsettings.json
        services.Configure<JwtOptions>(
            configuration.GetSection(JwtOptions.SectionName));

        var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>();
        if(jwtOptions == null)
        {
            throw new InvalidOperationException("JWT options are not configured properly.");
        }
        // Bearer Options
        services
            .AddAuthentication(
                JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = jwtOptions.Issuer,

                        ValidateAudience = true,
                        ValidAudience = jwtOptions.Audience,

                        ValidateLifetime = true,

                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey =
                            new SymmetricSecurityKey(
                                Encoding.UTF8.GetBytes(
                                    jwtOptions.SecretKey)),

                        RoleClaimType = "role",
                        NameClaimType = "sub",

                        ClockSkew = TimeSpan.Zero
                    };

                // For the whiteboard hub, the token is passed in the query string.
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var accountId))
                        {
                            context.Fail("Invalid account.");
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<TutoringDbContext>();
                        var active = await db.UserAccounts.AsNoTracking().AnyAsync(
                            account => account.Id == new UserAccountId(accountId) && account.Status == AccountStatus.Active,
                            context.HttpContext.RequestAborted);
                        if (!active)
                        {
                            context.Fail("The account is no longer active.");
                        }
                    },
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"].ToString();

                        if (
                            !string.IsNullOrEmpty(accessToken) &&
                            context.Request.Path.StartsWithSegments(LessonWhiteboardHub.Route))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    },
                };

                // Refresh token options are configured in appsettings.json
            });
            services.Configure<RefreshTokenOptions>(
                configuration.GetSection(RefreshTokenOptions.SectionName));

        // Password policy options
        services.Configure<PasswordPolicyOptions>(
            configuration.GetSection(PasswordPolicyOptions.SectionName));
        services.AddScoped<LoginSessionIssuer>();
        services.AddAuthorization();

        return services;
    }
}
