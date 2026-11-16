using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Time;

/// <summary>
/// Calls the real TimeAPI.io through the production registration and default settings.
/// Explicit: it never runs in the normal test run, only with
/// <c>dotnet test --solution TimeClock.sln --explicit only</c>.
/// </summary>
public sealed class TimeApiLiveSmokeTests
{
    [Fact(Explicit = true)]
    public async Task Live_time_api_returns_a_valid_zurich_instant()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: false)
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthoritativeTime(configuration);
        await using var provider = services.BuildServiceProvider();

        var instant = await provider.GetRequiredService<IAuthoritativeTimeProvider>()
            .GetCurrentUtcAsync(TestContext.Current.CancellationToken);

        Assert.Equal(DateTimeKind.Utc, instant.Kind);
        Assert.Equal(0, instant.Ticks % TimeSpan.TicksPerMillisecond);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Live TimeAPI.io instant (UTC, floored): {instant:yyyy-MM-ddTHH:mm:ss.fffZ}");
    }
}
