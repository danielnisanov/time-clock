using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Time;

public sealed class TimeServiceUnavailableExceptionHandlerTests
{
    private static async Task<(bool Handled, HttpContext Context, string Body)> HandleAsync(Exception exception)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddProblemDetails();
        await using var provider = services.BuildServiceProvider();

        var context = new DefaultHttpContext { RequestServices = provider };
        context.Response.Body = new MemoryStream();
        var handler = new TimeServiceUnavailableExceptionHandler(provider.GetRequiredService<IProblemDetailsService>());

        var handled = await handler.TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken);
        return (handled, context, body);
    }

    [Fact]
    public async Task Time_service_failure_becomes_503_problem_details_with_stable_code()
    {
        var exception = new TimeServiceUnavailableException(
            TimeServiceFailure.HttpError, "The time API returned HTTP 502 from https://timeapi.io/internal-detail.");

        var (handled, context, body) = await HandleAsync(exception);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);

        using var json = JsonDocument.Parse(body);
        Assert.Equal("TIME_SERVICE_UNAVAILABLE", json.RootElement.GetProperty("code").GetString());
        Assert.Equal(503, json.RootElement.GetProperty("status").GetInt32());

        // No internal details: neither the exception message, the URL nor the upstream status.
        Assert.DoesNotContain("timeapi.io", body);
        Assert.DoesNotContain("502", body);
        Assert.DoesNotContain("HttpError", body);
    }

    [Fact]
    public async Task Other_exceptions_are_left_to_other_handlers()
    {
        var (handled, _, body) = await HandleAsync(new InvalidOperationException("unrelated"));

        Assert.False(handled);
        Assert.Empty(body);
    }
}
