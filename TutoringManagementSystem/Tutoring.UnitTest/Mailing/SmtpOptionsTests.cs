using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tutoring.Infrastructure;
using Tutoring.Infrastructure.Mailing;

namespace Tutoring.UnitTest.Mailing;

public sealed class SmtpOptionsTests
{
    [Fact]
    public void DefaultConfiguration_ShouldSupportLocalMailpit()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var services = new ServiceCollection()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();

        Assert.IsType<SmtpMailer>(services.GetRequiredService<IMailer>());
        var options = services.GetRequiredService<IOptions<SmtpOptions>>().Value;
        Assert.False(options.UseStartTls);
        Assert.Empty(options.UserName);
        Assert.Empty(options.Password);
    }

    [Fact]
    public void ResendConfiguration_ShouldBindTlsAndCredentials()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Smtp:Host"] = "smtp.resend.com",
                ["Smtp:Port"] = "587",
                ["Smtp:UseStartTls"] = "true",
                ["Smtp:UserName"] = "resend",
                ["Smtp:Password"] = "test-api-key",
                ["Smtp:FromEmail"] = "noreply@notify-dev.example.com"
            })
            .Build();
        using var services = new ServiceCollection()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();

        Assert.IsType<SmtpMailer>(services.GetRequiredService<IMailer>());
        var options = services.GetRequiredService<IOptions<SmtpOptions>>().Value;
        Assert.Equal("smtp.resend.com", options.Host);
        Assert.Equal(587, options.Port);
        Assert.True(options.UseStartTls);
        Assert.Equal("resend", options.UserName);
        Assert.Equal("test-api-key", options.Password);
        Assert.Equal("noreply@notify-dev.example.com", options.FromEmail);
    }

    [Theory]
    [InlineData("resend", "test-api-key", false)]
    [InlineData("resend", "", true)]
    [InlineData("", "test-api-key", true)]
    public void InvalidCredentials_ShouldPreventMailerCreation(
        string userName, string password, bool useStartTls)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Smtp:UserName"] = userName,
                ["Smtp:Password"] = password,
                ["Smtp:UseStartTls"] = useStartTls.ToString()
            })
            .Build();
        using var services = new ServiceCollection()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IMailer>());
    }

    [Theory]
    [InlineData("", 587, "sender@example.com")]
    [InlineData("smtp.resend.com", 0, "sender@example.com")]
    [InlineData("smtp.resend.com", 65536, "sender@example.com")]
    [InlineData("smtp.resend.com", 587, "not-an-email")]
    public void InvalidEndpointOrSender_ShouldBeRejected(string host, int port, string fromEmail)
    {
        var options = new SmtpOptions
        {
            Host = host,
            Port = port,
            FromEmail = fromEmail
        };

        Assert.False(SmtpOptions.IsValid(options));
    }
}
