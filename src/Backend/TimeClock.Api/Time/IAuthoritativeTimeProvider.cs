namespace TimeClock.Api.Time;

/// <summary>
/// The only source of time for recorded attendance timestamps (CLAUDE.md rule 1).
/// </summary>
public interface IAuthoritativeTimeProvider
{
    /// <summary>
    /// Returns the current instant from the external time API as UTC
    /// (<see cref="DateTimeKind.Utc"/>), floored to whole milliseconds.
    /// </summary>
    /// <exception cref="TimeServiceUnavailableException">
    /// The time could not be obtained or the response was invalid. There is no fallback value.
    /// </exception>
    Task<DateTime> GetCurrentUtcAsync(CancellationToken cancellationToken);
}
