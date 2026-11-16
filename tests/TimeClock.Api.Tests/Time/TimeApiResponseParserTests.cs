using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Time;

/// <summary>Checks 2 to 6 of Decision 3, the Zurich DST transitions of 2026, and the floor rule.</summary>
public sealed class TimeApiResponseParserTests
{
    private static readonly TimeZoneInfo Zurich = ZurichTimeZone.Load();

    private static string Body(string dateTime, int utcOffsetSeconds, string timezone = "Europe/Zurich") =>
        $$"""{"date_time":"{{dateTime}}","date":"x","time":"x","day_of_week":"x","dst_active":false,"timezone":"{{timezone}}","utc_offset_seconds":{{utcOffsetSeconds}}}""";

    private static DateTime Utc(string isoUtc) =>
        DateTime.SpecifyKind(DateTime.Parse(isoUtc, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal), DateTimeKind.Utc);

    private static DateTime AssertValid(string body)
    {
        var result = TimeApiResponseParser.Parse(body, Zurich);
        Assert.Null(result.Error);
        var instant = Assert.NotNull(result.UtcInstant);
        Assert.Equal(DateTimeKind.Utc, instant.Kind);
        return instant;
    }

    private static string AssertInvalid(string body)
    {
        var result = TimeApiResponseParser.Parse(body, Zurich);
        Assert.Null(result.UtcInstant);
        return Assert.IsType<string>(result.Error);
    }

    [Fact]
    public void Real_captured_response_is_accepted_and_floored()
    {
        // Verbatim body from docs/spikes/001-time-provider-responses.md.
        const string body = """{"date_time":"2026-11-16T15:20:18.486530+01:00","date":"2026-11-16","time":"15:20:18.486530","day_of_week":"Monday","dst_active":false,"timezone":"Europe/Zurich","utc_offset_seconds":3600}""";

        Assert.Equal(Utc("2026-11-16T14:20:18.486Z"), AssertValid(body));
    }

    // Spring forward: 2026-03-29 01:00 UTC, Zurich +01:00 -> +02:00.
    // Fall back:      2026-10-25 01:00 UTC, Zurich +02:00 -> +01:00.
    // utc_offset_seconds always matches the stated offset, so check 6 (Zurich rules) decides.
    [Theory]
    [InlineData("2026-03-29T01:59:59.999+01:00", 3600, "2026-03-29T00:59:59.999Z")]
    [InlineData("2026-03-29T03:00:00+02:00", 7200, "2026-03-29T01:00:00.000Z")]
    [InlineData("2026-10-25T02:59:59.999+02:00", 7200, "2026-10-25T00:59:59.999Z")]
    [InlineData("2026-10-25T02:00:00+01:00", 3600, "2026-10-25T01:00:00.000Z")]
    [InlineData("2026-10-25T02:30:00+02:00", 7200, "2026-10-25T00:30:00.000Z")] // ambiguous local hour, first pass
    [InlineData("2026-10-25T02:30:00+01:00", 3600, "2026-10-25T01:30:00.000Z")] // ambiguous local hour, second pass
    public void Offset_matching_zurich_rules_around_transitions_is_accepted(string dateTime, int offsetSeconds, string expectedUtc)
    {
        Assert.Equal(Utc(expectedUtc), AssertValid(Body(dateTime, offsetSeconds)));
    }

    [Theory]
    [InlineData("2026-03-29T02:59:59.999+02:00", 7200)] // 00:59:59.999Z is still +01:00
    [InlineData("2026-03-29T02:00:00+01:00", 3600)]     // 01:00Z is already +02:00
    [InlineData("2026-10-25T01:59:59.999+01:00", 3600)] // 00:59:59.999Z is still +02:00
    [InlineData("2026-10-25T03:00:00+02:00", 7200)]     // 01:00Z is already +01:00
    public void Offset_contradicting_zurich_rules_around_transitions_is_rejected(string dateTime, int offsetSeconds)
    {
        Assert.Contains("Europe/Zurich offset", AssertInvalid(Body(dateTime, offsetSeconds)));
    }

    [Theory]
    [InlineData("2026-11-16T14:52:05.853685+01:00", "2026-11-16T13:52:05.853Z")]
    [InlineData("2026-11-16T14:52:05.999999+01:00", "2026-11-16T13:52:05.999Z")] // never rounds up to the next second
    [InlineData("2026-11-16T14:52:05.000+01:00", "2026-11-16T13:52:05.000Z")]
    [InlineData("2026-11-16T15:20:18+01:00", "2026-11-16T14:20:18.000Z")]          // no fraction digits
    [InlineData("2026-11-16T15:20:18.4865301+01:00", "2026-11-16T14:20:18.486Z")]  // 7 fraction digits
    public void Instant_is_floored_to_whole_milliseconds(string dateTime, string expectedUtc)
    {
        var instant = AssertValid(Body(dateTime, 3600));

        Assert.Equal(Utc(expectedUtc), instant);
        Assert.Equal(0, instant.Ticks % TimeSpan.TicksPerMillisecond);
    }

    [Fact]
    public void Date_time_without_offset_is_rejected()
    {
        Assert.Contains("explicit offset", AssertInvalid(Body("2026-11-16T15:20:18.486530", 3600)));
    }

    [Theory]
    [InlineData("not a date")]
    [InlineData("2026-13-16T15:20:18+01:00")]
    [InlineData("2026-11-16 15:20:18+01:00")]
    [InlineData("")]
    public void Unparseable_date_time_is_rejected(string dateTime)
    {
        Assert.Contains("explicit offset", AssertInvalid(Body(dateTime, 3600)));
    }

    [Fact]
    public void Other_timezone_is_rejected_even_with_the_same_offset()
    {
        Assert.Contains("Unexpected timezone", AssertInvalid(Body("2026-11-16T15:20:18+01:00", 3600, "Europe/Berlin")));
    }

    [Fact]
    public void Offset_differing_from_utc_offset_seconds_is_rejected()
    {
        Assert.Contains("differs from utc_offset_seconds", AssertInvalid(Body("2026-11-16T15:20:18+01:00", 7200)));
    }

    [Theory]
    [InlineData("""{"timezone":"Europe/Zurich","utc_offset_seconds":3600}""")]                                     // date_time missing
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","utc_offset_seconds":3600}""")]                        // timezone missing
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","timezone":"Europe/Zurich"}""")]                       // utc_offset_seconds missing
    [InlineData("""{"date_time":1794842418,"timezone":"Europe/Zurich","utc_offset_seconds":3600}""")]              // date_time as number
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","timezone":1,"utc_offset_seconds":3600}""")]           // timezone as number
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","timezone":"Europe/Zurich","utc_offset_seconds":"3600"}""")] // offset as string
    [InlineData("""{"date_time":"2026-11-16T15:20:18+01:00","timezone":"Europe/Zurich","utc_offset_seconds":3600.5}""")] // offset not an integer
    [InlineData("""{"date_time":null,"timezone":"Europe/Zurich","utc_offset_seconds":3600}""")]                    // null
    public void Missing_or_mistyped_fields_are_rejected(string body)
    {
        Assert.Contains("Missing or mistyped field", AssertInvalid(body));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("Invalid Timezone")]
    public void Malformed_json_is_rejected(string body)
    {
        Assert.Contains("not valid JSON", AssertInvalid(body));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"2026-11-16T15:20:18+01:00\"")]
    public void Json_that_is_not_an_object_is_rejected(string body)
    {
        Assert.Contains("not a JSON object", AssertInvalid(body));
    }
}
