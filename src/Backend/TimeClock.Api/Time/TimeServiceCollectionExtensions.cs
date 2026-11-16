using Microsoft.Extensions.Options;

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

        return services.AddHttpClient<IAuthoritativeTimeProvider, TimeApiIoTimeProvider>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<TimeApiOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            // Timeouts are enforced by the resilience pipeline, not by HttpClient.Timeout.
            client.Timeout = Timeout.InfiniteTimeSpan;
        });
    }
}
