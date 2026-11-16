using System.Net;
using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Time;

/// <summary>
/// The HTTP provider through the production registration, with a stub primary handler.
/// Every test asserts the number of attempts. No test reaches the network.
/// </summary>
public sealed class TimeApiIoTimeProviderTests
{
    private const string ValidBody =
        """{"date_time":"2026-11-16T15:20:18.486530+01:00","date":"2026-11-16","time":"15:20:18.486530","day_of_week":"Monday","dst_active":false,"timezone":"Europe/Zurich","utc_offset_seconds":3600}""";

    private static readonly DateTime ValidInstant = new(2026, 11, 16, 14, 20, 18, 486, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Valid_response_returns_floored_utc_instant_from_the_v1_zone_endpoint()
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(ScriptedHttpHandler.Json(ValidBody)));

        var instant = await harness.Provider.GetCurrentUtcAsync(Ct);

        Assert.Equal(ValidInstant, instant);
        Assert.Equal(DateTimeKind.Utc, instant.Kind);
        Assert.Equal(1, harness.Handler.Attempts);
        Assert.Equal(
            new Uri(TimeProviderHarness.TestBaseUrl + "api/v1/time/current/zone?timezone=Europe/Zurich"),
            harness.Handler.LastRequestUri);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"date_time":"2026-11-16T15:20:18.486530","timezone":"Europe/Zurich","utc_offset_seconds":3600}""")]
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","timezone":"Europe/Berlin","utc_offset_seconds":3600}""")]
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","timezone":"Europe/Zurich","utc_offset_seconds":7200}""")]
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","timezone":"Europe/Zurich","utc_offset_seconds":"3600"}""")]
    [InlineData("""{"date_time":"2026-10-25T03:00:00+02:00","timezone":"Europe/Zurich","utc_offset_seconds":7200}""")]
    public async Task Invalid_response_is_rejected_after_one_attempt(string body)
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(ScriptedHttpHandler.Json(body)));

        var exception = await Assert.ThrowsAsync<TimeServiceUnavailableException>(
            () => harness.Provider.GetCurrentUtcAsync(Ct));

        Assert.Equal(TimeServiceFailure.InvalidResponse, exception.Failure);
        Assert.Equal(1, harness.Handler.Attempts);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Non_transient_http_error_is_not_retried(HttpStatusCode statusCode)
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(ScriptedHttpHandler.Status(statusCode)));

        var exception = await Assert.ThrowsAsync<TimeServiceUnavailableException>(
            () => harness.Provider.GetCurrentUtcAsync(Ct));

        Assert.Equal(TimeServiceFailure.HttpError, exception.Failure);
        Assert.Equal(1, harness.Handler.Attempts);
    }
}
