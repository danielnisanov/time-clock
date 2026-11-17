using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Api;

/// <summary>
/// Test double for the time source ("Tests, using a fake provider" in CLAUDE.md rule 1).
/// Returns scripted, fixed instants or fails; never reads a clock.
/// </summary>
public sealed class FakeAuthoritativeTimeProvider : IAuthoritativeTimeProvider
{
    private Func<CancellationToken, Task<DateTime>> _next =
        _ => throw new InvalidOperationException("The test did not script a time.");

    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public void Returns(DateTime utc)
    {
        EnsureUtc(utc);
        _next = _ => Task.FromResult(utc);
    }

    public void Fails() =>
        _next = _ => Task.FromException<DateTime>(
            new TimeServiceUnavailableException(TimeServiceFailure.Timeout, "Scripted test failure."));

    /// <summary>
    /// Holds every caller until <paramref name="callers"/> calls have arrived, then releases
    /// them together, so concurrent requests reach the database at the same moment.
    /// </summary>
    public void ReturnsTogether(DateTime utc, int callers)
    {
        EnsureUtc(utc);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrived = 0;
        _next = async cancellationToken =>
        {
            if (Interlocked.Increment(ref arrived) == callers)
            {
                gate.TrySetResult();
            }

            await gate.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            return utc;
        };
    }

    public Task<DateTime> GetCurrentUtcAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return _next(cancellationToken);
    }

    private static void EnsureUtc(DateTime utc)
    {
        if (utc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Scripted times must be UTC.", nameof(utc));
        }
    }
}
