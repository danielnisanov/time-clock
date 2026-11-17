using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TimeClock.Api.Auth;
using TimeClock.Api.Data;

namespace TimeClock.Api.Tests.Api;

/// <summary>Signing key handling (Decision 11): fail fast outside Development, random key in Development.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SigningKeyTests(SqlServerFixture database)
{
    [Theory]
    [InlineData("")]                                   // missing
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==")]           // 16 bytes: too short
    [InlineData("this is not base64!")]                // not base64
    public void Startup_fails_outside_development_without_a_valid_key(string signingKey)
    {
        using var factory = new ApiFactory(
            database.ConnectionString,
            new ApiFactoryOptions { Settings = { ["Jwt:SigningKey"] = signingKey } });

        var exception = Record.Exception(() => factory.CreateClient());

        var validation = Assert.IsType<OptionsValidationException>(Unwrap(exception));
        Assert.Contains("Jwt:SigningKey", validation.Message);
    }

    [Fact]
    public async Task Development_without_a_key_starts_with_a_random_key_and_warns()
    {
        // Development migrates and seeds at startup, so it gets its own database.
        using var factory = new ApiFactory(
            database.ConnectionStringFor("SigningKeyDevelopmentCheck"),
            new ApiFactoryOptions
            {
                Environment = "Development",
                IncludeProbeController = true,
                Settings = { ["Jwt:SigningKey"] = "" },
            });
        _ = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var demoEmployee = await scope.ServiceProvider.GetRequiredService<TimeClockDbContext>()
            .Employees.FirstAsync(TestContext.Current.CancellationToken);
        using var client = factory.CreateClientFor(demoEmployee);

        var response = await client.GetAsync("/test-probe/unmarked", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(factory.Logs.Entries, e => e.Contains("random in-memory signing key"));
        Assert.True(string.IsNullOrEmpty(factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value.SigningKey));
    }

    private static Exception? Unwrap(Exception? exception)
    {
        while (exception is not null and not OptionsValidationException && exception.InnerException is not null)
        {
            exception = exception.InnerException;
        }

        return exception;
    }
}
