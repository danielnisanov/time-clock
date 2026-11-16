using System.Globalization;
using System.Text.Json;

namespace TimeClock.Api.Time;

/// <summary>Outcome of parsing a TimeAPI.io response: a UTC instant, or the reason it was rejected.</summary>
public readonly record struct TimeApiParseResult(DateTime? UtcInstant, string? Error)
{
    public static TimeApiParseResult Valid(DateTime utcInstant) => new(utcInstant, null);

    public static TimeApiParseResult Invalid(string error) => new(null, error);
}

/// <summary>
/// Validates a successful (2xx) TimeAPI.io v1 response body against checks 2 to 6 of
/// Decision 3, and floors the instant to whole milliseconds. Pure: no I/O and no clock.
/// </summary>
public static class TimeApiResponseParser
{
    // Requires an explicit offset (zzz). DateTimeOffset.Parse is deliberately not used: for
    // input without an offset it would silently assume the server's local time zone.
    // The fraction (.FFFFFFF) is optional and may have up to 7 digits.
    private const string DateTimeFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz";

    public static TimeApiParseResult Parse(string body, TimeZoneInfo zurich)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return TimeApiParseResult.Invalid("Body is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return TimeApiParseResult.Invalid("Body is not a JSON object.");
            }

            // Check 2: required fields with the expected JSON types.
            if (!TryGetString(root, "date_time", out var dateTimeText)
                || !TryGetString(root, "timezone", out var timezone)
                || !root.TryGetProperty("utc_offset_seconds", out var offsetElement)
                || offsetElement.ValueKind != JsonValueKind.Number
                || !offsetElement.TryGetInt32(out var utcOffsetSeconds))
            {
                return TimeApiParseResult.Invalid(
                    "Missing or mistyped field: date_time and timezone must be strings, utc_offset_seconds an integer.");
            }

            // Check 3: the zone we asked for.
            if (!string.Equals(timezone, ZurichTimeZone.Id, StringComparison.Ordinal))
            {
                return TimeApiParseResult.Invalid($"Unexpected timezone '{timezone}'.");
            }

            // Check 4: a timestamp with an explicit offset.
            if (!DateTimeOffset.TryParseExact(
                    dateTimeText, DateTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return TimeApiParseResult.Invalid("date_time is not a timestamp with an explicit offset.");
            }

            // Check 5: the offset agrees with utc_offset_seconds.
            if (parsed.Offset != TimeSpan.FromSeconds(utcOffsetSeconds))
            {
                return TimeApiParseResult.Invalid(
                    $"Offset {parsed.Offset} in date_time differs from utc_offset_seconds {utcOffsetSeconds}.");
            }

            // Check 6: the offset agrees with the Europe/Zurich rules for that instant.
            // Uses the time zone rules database, not the current clock.
            var expectedOffset = zurich.GetUtcOffset(parsed.UtcDateTime);
            if (parsed.Offset != expectedOffset)
            {
                return TimeApiParseResult.Invalid(
                    $"Offset {parsed.Offset} does not match the Europe/Zurich offset {expectedOffset} for that instant.");
            }

            return TimeApiParseResult.Valid(FloorToMilliseconds(parsed.UtcDateTime));
        }
    }

    /// <summary>Rounds down to the start of the millisecond (never up), keeping DateTimeKind.Utc.</summary>
    public static DateTime FloorToMilliseconds(DateTime utc) =>
        new(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);

    private static bool TryGetString(JsonElement root, string name, out string value)
    {
        if (root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString()!;
            return true;
        }

        value = string.Empty;
        return false;
    }
}
