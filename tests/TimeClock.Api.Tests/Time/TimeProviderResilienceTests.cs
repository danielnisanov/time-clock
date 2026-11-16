using System.Net;
using TimeClock.Api.Time;
using static TimeClock.Api.Tests.Time.ScriptedHttpHandler;

namespace TimeClock.Api.Tests.Time;

/// <summary>
/// Retry and timeout behavior of the real resilience pipeline (plan 004), driven by the stub.
/// Settings: attempt timeout 250 ms, 3 attempts, base delay 1 ms, total budget 5 s.
/// </summary>
public sealed class TimeProviderResilienceTests
{
    private const string ValidBody =
        """{"date_time":"2026-11-16T15:20:18.486530+01:00","timezone":"Europe/Zurich","utc_offset_seconds":3600}""";

    private static readonly DateTime ValidInstant = new(2026, 11, 16, 14, 20, 18, 486, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<TimeServiceUnavailableException> AssertUnavailable(TimeProviderHarness harness) =>
        await Assert.ThrowsAsync<TimeServiceUnavailableException>(() => harness.Provider.GetCurrentUtcAsync(Ct));

    [Fact]
    public async Task Timeout_on_every_attempt_exhausts_retries_then_fails()
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(Hang()));

        var exception = await AssertUnavailable(harness);

        Assert.Equal(TimeServiceFailure.Timeout, exception.Failure);
        Assert.Equal(3, harness.Handler.Attempts);
    }

    [Fact]
    public async Task Timeout_then_success_returns_the_instant()
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(Hang(), Json(ValidBody)));

        Assert.Equal(ValidInstant, await harness.Provider.GetCurrentUtcAsync(Ct));
        Assert.Equal(2, harness.Handler.Attempts);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Transient_http_error_on_every_attempt_exhausts_retries_then_fails(HttpStatusCode statusCode)
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(Status(statusCode)));

        var exception = await AssertUnavailable(harness);

        Assert.Equal(TimeServiceFailure.HttpError, exception.Failure);
        Assert.Equal(3, harness.Handler.Attempts);
    }

    [Fact]
    public async Task Too_many_requests_with_long_retry_after_does_not_extend_the_wait()
    {
        // Retry-After is ignored (ShouldRetryAfterHeader = false). If it were honored, the
        // first retry would wait an hour and the 5 s total budget would end the call as Timeout.
        var tooManyRequests = new Func<CancellationToken, Task<HttpResponseMessage>>(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromHours(1));
            return Task.FromResult(response);
        });
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(tooManyRequests, Json(ValidBody)));

        Assert.Equal(ValidInstant, await harness.Provider.GetCurrentUtcAsync(Ct));
        Assert.Equal(2, harness.Handler.Attempts);
    }

    [Fact]
    public async Task Connection_failure_is_retried()
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(ConnectionFailure()));

        var exception = await AssertUnavailable(harness);

        Assert.Equal(TimeServiceFailure.HttpError, exception.Failure);
        Assert.Equal(3, harness.Handler.Attempts);
    }

    [Fact]
    public async Task Transient_error_then_success_returns_the_instant()
    {
        using var harness = new TimeProviderHarness(
            new ScriptedHttpHandler(Status(HttpStatusCode.ServiceUnavailable), ConnectionFailure(), Json(ValidBody)));

        Assert.Equal(ValidInstant, await harness.Provider.GetCurrentUtcAsync(Ct));
        Assert.Equal(3, harness.Handler.Attempts);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Non_transient_http_error_is_not_retried(HttpStatusCode statusCode)
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(Status(statusCode), Json(ValidBody)));

        var exception = await AssertUnavailable(harness);

        Assert.Equal(TimeServiceFailure.HttpError, exception.Failure);
        Assert.Equal(1, harness.Handler.Attempts);
    }

    [Fact]
    public async Task Invalid_response_is_not_retried()
    {
        using var harness = new TimeProviderHarness(new ScriptedHttpHandler(Json("{"), Json(ValidBody)));

        var exception = await AssertUnavailable(harness);

        Assert.Equal(TimeServiceFailure.InvalidResponse, exception.Failure);
        Assert.Equal(1, harness.Handler.Attempts);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task Attempt_count_follows_configuration(int maxAttempts)
    {
        using var harness = new TimeProviderHarness(
            new ScriptedHttpHandler(Status(HttpStatusCode.ServiceUnavailable)),
            new Dictionary<string, string?> { ["TimeApi:MaxAttempts"] = maxAttempts.ToString() });

        await AssertUnavailable(harness);

        Assert.Equal(maxAttempts, harness.Handler.Attempts);
    }

    [Fact]
    public async Task Total_timeout_ends_the_call_before_all_attempts_are_used()
    {
        // Attempt timeout 250 ms, total budget 300 ms: the budget runs out during the second attempt.
        using var harness = new TimeProviderHarness(
            new ScriptedHttpHandler(Hang()),
            new Dictionary<string, string?> { ["TimeApi:TotalTimeoutMs"] = "300" });

        var exception = await AssertUnavailable(harness);

        Assert.Equal(TimeServiceFailure.Timeout, exception.Failure);
        Assert.InRange(harness.Handler.Attempts, 1, 2);
    }
}
