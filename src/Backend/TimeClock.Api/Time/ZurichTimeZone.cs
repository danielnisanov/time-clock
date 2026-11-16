namespace TimeClock.Api.Time;

/// <summary>
/// Access to the Europe/Zurich time zone rules from the host's time zone database.
/// The rules are used to convert stored UTC instants for display and to validate the
/// offset returned by the time API. They are never used to obtain the current time.
/// </summary>
public static class ZurichTimeZone
{
    public const string Id = "Europe/Zurich";

    /// <summary>
    /// Loads the Europe/Zurich rules, or throws if the host has no usable time zone data
    /// for that zone. Called once at startup so a missing database stops the application
    /// immediately instead of failing at the first punch.
    /// </summary>
    public static TimeZoneInfo Load()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(Id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException(
                $"Time zone '{Id}' is not available on this host. Install the IANA time zone database (tzdata).",
                ex);
        }
    }
}
