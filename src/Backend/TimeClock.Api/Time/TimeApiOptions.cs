using System.ComponentModel.DataAnnotations;

namespace TimeClock.Api.Time;

/// <summary>Settings for the TimeAPI.io client (assumption A3). Validated at startup.</summary>
public sealed class TimeApiOptions
{
    public const string SectionName = "TimeApi";

    [Required]
    public string BaseUrl { get; set; } = "https://timeapi.io/";

    [Range(100, 10_000)]
    public int AttemptTimeoutMs { get; set; } = 3_000;

    /// <summary>Total number of attempts, including the first one.</summary>
    [Range(1, 5)]
    public int MaxAttempts { get; set; } = 3;

    [Range(0, 2_000)]
    public int BaseDelayMs { get; set; } = 200;

    /// <summary>Upper bound for the whole call, including retries and delays.</summary>
    [Range(100, 60_000)]
    public int TotalTimeoutMs { get; set; } = 10_000;
}
