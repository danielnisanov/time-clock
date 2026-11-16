using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Time;

/// <summary>
/// Builds the provider through the production registration (<see cref="TimeServiceCollectionExtensions.AddAuthoritativeTime"/>)
/// with the stub as the primary handler, so the real resilience pipeline runs in the tests.
/// </summary>
internal sealed class TimeProviderHarness : IDisposable
{
    // ".invalid" never resolves (RFC 2606), so a request that bypassed the stub would fail.
    public const string TestBaseUrl = "https://timeapi.invalid/";

    private readonly ServiceProvider _services;

    public TimeProviderHarness(ScriptedHttpHandler handler, IDictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["TimeApi:BaseUrl"] = TestBaseUrl,
            ["TimeApi:AttemptTimeoutMs"] = "250",
            ["TimeApi:MaxAttempts"] = "3",
            ["TimeApi:BaseDelayMs"] = "1",
            ["TimeApi:TotalTimeoutMs"] = "5000",
        };
        foreach (var (key, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthoritativeTime(configuration).ConfigurePrimaryHttpMessageHandler(() => handler);
        _services = services.BuildServiceProvider();

        Handler = handler;
        Provider = _services.GetRequiredService<IAuthoritativeTimeProvider>();
    }

    public ScriptedHttpHandler Handler { get; }

    public IAuthoritativeTimeProvider Provider { get; }

    public void Dispose() => _services.Dispose();
}
