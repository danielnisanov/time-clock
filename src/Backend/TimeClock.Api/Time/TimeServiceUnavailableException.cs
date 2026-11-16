namespace TimeClock.Api.Time;

/// <summary>Why the authoritative time could not be obtained. Used for logging only.</summary>
public enum TimeServiceFailure
{
    Timeout,
    HttpError,
    InvalidResponse,
}

/// <summary>
/// The authoritative time is unavailable. The operation that needed it must be rejected
/// (fail closed); it is mapped to 503 with code TIME_SERVICE_UNAVAILABLE.
/// </summary>
public sealed class TimeServiceUnavailableException(
    TimeServiceFailure failure, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public TimeServiceFailure Failure { get; } = failure;
}
