using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;

namespace TimeClock.Api.Time;

public static class TimeServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IAuthoritativeTimeProvider"/> with its options and typed HttpClient.
    /// Used by Program.cs and by the tests, so the tests exercise the real registration.
    /// </summary>
    public static IHttpClientBuilder AddAuthoritativeTime(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<TimeApiOptions>()
            .Bind(configuration.GetSection(TimeApiOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps,
                "TimeApi:BaseUrl must be an absolute HTTPS URL.")
            .Validate(
                o => o.TotalTimeoutMs >= o.AttemptTimeoutMs,
                "TimeApi:TotalTimeoutMs must be at least TimeApi:AttemptTimeoutMs.")
            .ValidateOnStart();

        var httpClientBuilder = services.AddHttpClient<IAuthoritativeTimeProvider, TimeApiIoTimeProvider>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<TimeApiOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            // Timeouts are enforced by the resilience pipeline, not by HttpClient.Timeout.
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        // Plan 004: total timeout -> retry (transient failures only) -> timeout per attempt.
        // The library measures elapsed durations for these timeouts and delays; it never
        // produces a recorded timestamp (Decision 3).
        httpClientBuilder.AddResilienceHandler("time-api", (pipeline, context) =>
        {
            var options = context.ServiceProvider.GetRequiredService<IOptions<TimeApiOptions>>().Value;

            pipeline.AddTimeout(TimeSpan.FromMilliseconds(options.TotalTimeoutMs));

            if (options.MaxAttempts > 1)
            {
                pipeline.AddRetry(new HttpRetryStrategyOptions
                {
                    // Default predicate: HttpRequestException, attempt timeout, 5xx, 408, 429.
                    MaxRetryAttempts = options.MaxAttempts - 1,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromMilliseconds(options.BaseDelayMs),
                    // Keep the budget bounded: a 429 cannot ask us to wait longer.
                    ShouldRetryAfterHeader = false,
                });
            }

            pipeline.AddTimeout(TimeSpan.FromMilliseconds(options.AttemptTimeoutMs));
        });

        return httpClientBuilder;
    }
}
