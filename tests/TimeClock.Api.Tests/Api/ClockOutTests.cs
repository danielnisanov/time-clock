using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static TimeClock.Api.Tests.Api.ShiftTestData;

namespace TimeClock.Api.Tests.Api;

/// <summary>POST /api/shifts/clock-out (Decision 12) against real SQL Server with a fake time source.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ClockOutTests(SqlServerFixture database) : IDisposable
{
    private readonly ApiFactory _factory = new(database.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Clock_in_then_clock_out_closes_the_shift_with_correct_duration()
    {
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);
        _factory.Time.Returns(Utc(10, 6, 30, 0, 250));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/shifts/clock-in", null, Ct)).StatusCode);

        _factory.Time.Returns(Utc(10, 15, 0, 1, 250));
        var response = await client.PostAsync("/api/shifts/clock-out", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shift = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("2026-06-10T15:00:01.250Z", shift.GetProperty("clockOutUtc").GetString());
        Assert.Equal("2026-06-10T17:00:01.250+02:00", shift.GetProperty("clockOutZurich").GetString());
        Assert.Equal((8 * 3600) + (30 * 60) + 1, shift.GetProperty("durationSeconds").GetInt64());
        var row = Assert.Single(await database.ShiftsOfAsync(employee));
        Assert.Equal(Utc(10, 15, 0, 1, 250), row.ClockOutUtc);
        var current = await (await client.GetAsync("/api/shifts/current", Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.False(current.GetProperty("active").GetBoolean());
    }

    [Fact]
    public async Task Clock_out_without_an_active_shift_is_409_no_active_shift()
    {
        var employee = await database.AddEmployeeAsync();
        await database.AddShiftAsync(employee, Utc(11, 7, 0), Utc(11, 15, 0));
        _factory.Time.Returns(Utc(11, 16, 0));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-out", null, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Conflict, "NO_ACTIVE_SHIFT");
        Assert.Equal(Utc(11, 15, 0), Assert.Single(await database.ShiftsOfAsync(employee)).ClockOutUtc);
    }

    [Fact]
    public async Task Concurrent_clock_outs_close_the_shift_exactly_once()
    {
        const int requests = 10;
        var employee = await database.AddEmployeeAsync();
        var history = await database.AddShiftAsync(employee, Utc(12, 7, 0), Utc(12, 15, 0));
        await database.AddShiftAsync(employee, Utc(13, 7, 0), null);
        using var client = _factory.CreateClientFor(employee);
        _factory.Time.ReturnsTogether(Utc(13, 15, 0), requests);

        var responses = await Task.WhenAll(Enumerable.Range(0, requests)
            .Select(_ => client.PostAsync("/api/shifts/clock-out", null, Ct)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            await ProblemAssert.IsProblemAsync(loser, HttpStatusCode.Conflict, "NO_ACTIVE_SHIFT");
        }

        var rows = await database.ShiftsOfAsync(employee);
        Assert.Equal(Utc(12, 15, 0), rows.Single(s => s.Id == history.Id).ClockOutUtc); // history untouched
        Assert.Equal(Utc(13, 15, 0), rows.Single(s => s.Id != history.Id).ClockOutUtc);
    }

    [Fact]
    public async Task Time_service_failure_is_503_and_leaves_the_shift_open()
    {
        var employee = await database.AddEmployeeAsync();
        await database.AddShiftAsync(employee, Utc(14, 7, 0), null);
        _factory.Time.Fails();
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-out", null, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.ServiceUnavailable, "TIME_SERVICE_UNAVAILABLE");
        var row = Assert.Single(await database.ShiftsOfAsync(employee));
        Assert.Equal(Utc(14, 7, 0), row.ClockInUtc);
        Assert.Null(row.ClockOutUtc);
    }

    [Fact]
    public async Task Clock_out_earlier_than_the_clock_in_is_503_time_not_plausible()
    {
        var employee = await database.AddEmployeeAsync();
        await database.AddShiftAsync(employee, Utc(15, 10, 0), null);
        _factory.Time.Returns(Utc(15, 9, 59, 59, 999));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-out", null, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.ServiceUnavailable, "TIME_NOT_PLAUSIBLE");
        Assert.Null(Assert.Single(await database.ShiftsOfAsync(employee)).ClockOutUtc);
    }

    [Fact]
    public async Task Clock_out_at_exactly_the_clock_in_time_is_allowed()
    {
        var employee = await database.AddEmployeeAsync();
        await database.AddShiftAsync(employee, Utc(16, 10, 0), null);
        _factory.Time.Returns(Utc(16, 10, 0));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-out", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("durationSeconds").GetInt64());
    }

    [Fact]
    public async Task An_employee_can_never_close_another_employees_shift()
    {
        var owner = await database.AddEmployeeAsync();
        var other = await database.AddEmployeeAsync();
        await database.AddShiftAsync(owner, Utc(17, 7, 0), null);
        _factory.Time.Returns(Utc(17, 15, 0));
        using var client = _factory.CreateClientFor(other);

        // Even with the owner's id in the body and the query string.
        var response = await client.PostAsJsonAsync(
            $"/api/shifts/clock-out?employeeId={owner.Id}",
            new { employeeId = owner.Id, clockOutUtc = "2026-06-17T15:00:00Z" },
            Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Conflict, "NO_ACTIVE_SHIFT");
        Assert.Null(Assert.Single(await database.ShiftsOfAsync(owner)).ClockOutUtc);
    }

    [Fact]
    public async Task Timestamp_in_the_body_is_ignored()
    {
        var employee = await database.AddEmployeeAsync();
        await database.AddShiftAsync(employee, Utc(18, 7, 0), null);
        _factory.Time.Returns(Utc(18, 15, 0));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsJsonAsync(
            "/api/shifts/clock-out", new { clockOutUtc = "2026-06-18T23:59:00Z", timestamp = "2026-06-18T23:59:00Z" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Utc(18, 15, 0), Assert.Single(await database.ShiftsOfAsync(employee)).ClockOutUtc);
    }

    public void Dispose() => _factory.Dispose();
}
