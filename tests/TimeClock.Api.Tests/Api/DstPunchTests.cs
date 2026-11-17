using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TimeClock.Api.Tests.Api;

/// <summary>
/// Clock in and clock out through the endpoints around the 2026 DST transitions (plan 007).
/// Plausibility, the conditional update and durations must use UTC, never Zurich wall time:
/// during the autumn fall-back hour the wall time repeats, so a later instant can show an
/// earlier wall time.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DstPunchTests(SqlServerFixture database) : IDisposable
{
    private readonly ApiFactory _factory = new(database.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTime Utc(string value) =>
        DateTime.Parse(value, null, System.Globalization.DateTimeStyles.AdjustToUniversal);

    private async Task<JsonElement> PunchAsync(HttpClient client, string action, string utc)
    {
        _factory.Time.Returns(Utc(utc));
        var response = await client.PostAsync($"/api/shifts/{action}", null, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{action} at {utc}: expected 200, got {(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement;
    }

    [Fact]
    public async Task Punches_in_the_repeated_fall_back_hour_follow_utc_not_wall_time()
    {
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);

        // First pass of the hour (summer time, +02:00): 02:00 to 02:10.
        await PunchAsync(client, "clock-in", "2026-10-25T00:00:00Z");
        var first = await PunchAsync(client, "clock-out", "2026-10-25T00:10:00Z");
        Assert.Equal("2026-10-25T02:10:00.000+02:00", first.GetProperty("clockOutZurich").GetString());
        Assert.Equal(600, first.GetProperty("durationSeconds").GetInt64());

        // Second pass (winter time, +01:00): 02:05 is an earlier wall time than the previous
        // clock-out at 02:10, but 55 minutes later in UTC. It must not be "implausible".
        var second = await PunchAsync(client, "clock-in", "2026-10-25T01:05:00Z");
        Assert.Equal("2026-10-25T02:05:00.000+01:00", second.GetProperty("clockInZurich").GetString());

        // Clock-out at 02:30+01:00, 25 minutes later in UTC.
        var closed = await PunchAsync(client, "clock-out", "2026-10-25T01:30:00Z");
        Assert.Equal("2026-10-25T02:30:00.000+01:00", closed.GetProperty("clockOutZurich").GetString());
        Assert.Equal(1500, closed.GetProperty("durationSeconds").GetInt64());

        var rows = await database.ShiftsOfAsync(employee);
        Assert.Equal(2, rows.Count);
        Assert.Equal(Utc("2026-10-25T01:05:00Z"), rows[1].ClockInUtc);
    }

    [Fact]
    public async Task Clock_out_with_an_earlier_wall_time_in_the_fall_back_hour_is_allowed()
    {
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);

        // Clock in at 02:40+02:00, clock out at 02:15+01:00: the wall time goes back 25 minutes,
        // but 35 minutes pass in UTC.
        await PunchAsync(client, "clock-in", "2026-10-25T00:40:00Z");
        var closed = await PunchAsync(client, "clock-out", "2026-10-25T01:15:00Z");

        Assert.Equal("2026-10-25T02:40:00.000+02:00", closed.GetProperty("clockInZurich").GetString());
        Assert.Equal("2026-10-25T02:15:00.000+01:00", closed.GetProperty("clockOutZurich").GetString());
        Assert.Equal(2100, closed.GetProperty("durationSeconds").GetInt64());
    }

    [Fact]
    public async Task Punches_across_the_spring_forward_gap_last_one_second()
    {
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);

        // 01:59:59+01:00, then 03:00:00+02:00: the wall clock skips an hour, one second passes.
        await PunchAsync(client, "clock-in", "2026-03-29T00:59:59Z");
        var closed = await PunchAsync(client, "clock-out", "2026-03-29T01:00:00Z");

        Assert.Equal("2026-03-29T01:59:59.000+01:00", closed.GetProperty("clockInZurich").GetString());
        Assert.Equal("2026-03-29T03:00:00.000+02:00", closed.GetProperty("clockOutZurich").GetString());
        Assert.Equal(1, closed.GetProperty("durationSeconds").GetInt64());
    }

    public void Dispose() => _factory.Dispose();
}
