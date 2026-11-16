using Polly.Timeout;

namespace TimeClock.Api.Time;

/// <summary>
/// <see cref="IAuthoritativeTimeProvider"/> backed by TimeAPI.io v1 (Decision 3). Retries and
/// timeouts are applied by the resilience pipeline around the typed HttpClient.
/// </summary>
public sealed class TimeApiIoTimeProvider(HttpClient httpClient, ILogger<TimeApiIoTimeProvider> logger)
    : IAuthoritativeTimeProvider
{
    public const string RequestPath = "api/v1/time/current/zone?timezone=Europe/Zurich";

    private const int MaxLoggedBodyLength = 500;

    private readonly TimeZoneInfo _zurich = ZurichTimeZone.Load();

    public async Task<DateTime> GetCurrentUtcAsync(CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.GetAsync(RequestPath, cancellationToken);
        }
        catch (TimeoutRejectedException ex)
        {
            throw Unavailable(TimeServiceFailure.Timeout, "The time API did not answer within the time budget.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw Unavailable(TimeServiceFailure.HttpError, "The time API could not be reached.", ex);
        }

        using (response)
        {
            // Check 1: only 2xx bodies are read. Error bodies are never parsed (Decision 3).
            if (!response.IsSuccessStatusCode)
            {
                throw Unavailable(
                    TimeServiceFailure.HttpError, $"The time API returned HTTP {(int)response.StatusCode}.");
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var result = TimeApiResponseParser.Parse(body, _zurich);
            if (result.UtcInstant is not { } utcInstant)
            {
                logger.LogWarning(
                    "Rejected time API response body: {Body}",
                    body.Length <= MaxLoggedBodyLength ? body : body[..MaxLoggedBodyLength]);
                throw Unavailable(TimeServiceFailure.InvalidResponse, $"Invalid time API response: {result.Error}");
            }

            return utcInstant;
        }
    }

    private TimeServiceUnavailableException Unavailable(
        TimeServiceFailure failure, string message, Exception? innerException = null)
    {
        logger.LogWarning(innerException, "Time service unavailable ({Failure}): {Message}", failure, message);
        return new TimeServiceUnavailableException(failure, message, innerException);
    }
}
