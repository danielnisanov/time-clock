using System.Globalization;

namespace TimeClock.Api.Shifts;

/// <summary>
/// A shift as returned by the API (Decision 12). UTC values end in "Z"; Zurich values carry
/// an explicit offset, which keeps the ambiguous fall-back hour unambiguous. The duration is
/// computed from UTC; it is null while the shift is active.
/// </summary>
public sealed record ShiftResponse(
    int Id,
    string ClockInUtc,
    string? ClockOutUtc,
    string ClockInZurich,
    string? ClockOutZurich,
    long? DurationSeconds)
{
    private const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private const string OffsetFormat = "yyyy-MM-dd'T'HH:mm:ss.fffzzz";

    public static ShiftResponse From(Shift shift, TimeZoneInfo zurich) => new(
        shift.Id,
        FormatUtc(shift.ClockInUtc),
        shift.ClockOutUtc is { } clockOut ? FormatUtc(clockOut) : null,
        FormatZurich(shift.ClockInUtc, zurich),
        shift.ClockOutUtc is { } clockOutForZurich ? FormatZurich(clockOutForZurich, zurich) : null,
        shift.ClockOutUtc is { } end ? (end - shift.ClockInUtc).Ticks / TimeSpan.TicksPerSecond : null);

    private static string FormatUtc(DateTime utc) => utc.ToString(UtcFormat, CultureInfo.InvariantCulture);

    /// <summary>Display only: derived from the UTC instant with the time zone rules, not the clock.</summary>
    private static string FormatZurich(DateTime utc, TimeZoneInfo zurich) =>
        new DateTimeOffset(utc, TimeSpan.Zero)
            .ToOffset(zurich.GetUtcOffset(utc))
            .ToString(OffsetFormat, CultureInfo.InvariantCulture);
}

public sealed record CurrentShiftResponse(bool Active, ShiftResponse? Shift);

public sealed record ShiftPageResponse(IReadOnlyList<ShiftResponse> Items, int Page, int PageSize, int TotalCount);
