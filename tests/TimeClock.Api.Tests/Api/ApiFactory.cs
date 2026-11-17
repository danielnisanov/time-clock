using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Api;

/// <summary>
/// Hosts the real API in memory (environment "Testing" by default: no auto-migration, no
/// seed). The time source is replaced by <see cref="FakeAuthoritativeTimeProvider"/>.
/// </summary>
public sealed class ApiFactory(string connectionString, ApiFactoryOptions? options = null)
    : WebApplicationFactory<Program>
{
    private readonly ApiFactoryOptions _options = options ?? new ApiFactoryOptions();

    public FakeAuthoritativeTimeProvider Time { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_options.Environment);
        builder.UseSetting("ConnectionStrings:TimeClock", connectionString);
        foreach (var (key, value) in _options.Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAuthoritativeTimeProvider>();
            services.AddSingleton<IAuthoritativeTimeProvider>(Time);

            if (_options.IncludeProbeController)
            {
                services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly);
            }
        });
    }
}

public sealed class ApiFactoryOptions
{
    public string Environment { get; init; } = "Testing";

    public bool IncludeProbeController { get; init; }

    public Dictionary<string, string?> Settings { get; init; } = [];
}
