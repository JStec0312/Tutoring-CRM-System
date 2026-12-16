using Microsoft.Extensions.Configuration;

namespace Tutoring.UnitTest.StudentInvitations;

public sealed class EmailLinkConfigurationTests
{
    [Theory]
    [InlineData("Local", "http://localhost:8081")]
    [InlineData("Dev", "https://dev.tutoringcrm.pl")]
    [InlineData("IntegrationTests", "https://test.local")]
    public void EmailLinks_UseTheFrontendOfTheSelectedEnvironment(string environment, string frontendOrigin)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile($"appsettings.{environment}.json")
            .Build();

        Assert.Equal(frontendOrigin, configuration["StudentInvitations:FrontendBaseUrl"]);
        Assert.Equal(frontendOrigin + "/confirm-email", configuration["EmailVerification:ConfirmationUrl"]);
        Assert.Equal(frontendOrigin + "/reset-password", configuration["PasswordReset:ResetUrl"]);
    }

    [Fact]
    public void GlobalSettings_DoNotProvideLocalhostFallbacks()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .Build();

        foreach (var setting in configuration.AsEnumerable())
        {
            // Unix paths such as the refresh cookie path can parse as file URIs.
            if (Uri.TryCreate(setting.Value, UriKind.Absolute, out var url) &&
                (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
            {
                Assert.False(url.IsLoopback, $"{setting.Key} must be configured per environment.");
            }
        }
    }
}
