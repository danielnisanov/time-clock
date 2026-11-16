using System.Diagnostics;
using System.Net;
using System.Text;

namespace TimeClock.Api.Tests.Time;

/// <summary>
/// Stub primary handler for the time API client. Plays one scripted step per attempt (the last
/// step repeats) and counts attempts. Nothing ever goes to the network.
/// </summary>
internal sealed class ScriptedHttpHandler(params Func<CancellationToken, Task<HttpResponseMessage>>[] steps)
    : HttpMessageHandler
{
    private int _attempts;

    public int Attempts => Volatile.Read(ref _attempts);

    public Uri? LastRequestUri { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequestUri = request.RequestUri;
        var index = Interlocked.Increment(ref _attempts) - 1;
        return steps[Math.Min(index, steps.Length - 1)](cancellationToken);
    }

    public static Func<CancellationToken, Task<HttpResponseMessage>> Json(string body) =>
        _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });

    public static Func<CancellationToken, Task<HttpResponseMessage>> Status(HttpStatusCode statusCode) =>
        _ => Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent("error body that must never be parsed {", Encoding.UTF8, "text/plain"),
        });

    /// <summary>Never answers; only the attempt timeout (cancellation) ends it.</summary>
    public static Func<CancellationToken, Task<HttpResponseMessage>> Hang() =>
        async cancellationToken =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new UnreachableException();
        };

    public static Func<CancellationToken, Task<HttpResponseMessage>> ConnectionFailure() =>
        _ => Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection refused (stub)."));
}
