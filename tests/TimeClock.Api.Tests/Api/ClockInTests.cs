using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static TimeClock.Api.Tests.Api.ShiftTestData;

namespace TimeClock.Api.Tests.Api;

/// <summary>POST /api/shifts/clock-in (Decision 12) against real SQL Server with a fake time source.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ClockInTests(SqlServerFixture database) : IDisposable
{
    private readonly ApiFactory _factory = new(database.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Clock_in_records_the_authoritative_time()
    {
        var employee = await database.AddEmployeeAsync();
        _factory.Time.Returns(Utc(1, 7, 0, 5, 123));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-in", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shift = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("2026-06-01T07:00:05.123Z", shift.GetProperty("clockInUtc").GetString());
        Assert.Equal("2026-06-01T09:00:05.123+02:00", shift.GetProperty("clockInZurich").GetString());
        var row = Assert.Single(await database.ShiftsOfAsync(employee));
        Assert.Equal(Utc(1, 7, 0, 5, 123), row.ClockInUtc);
        Assert.Null(row.ClockOutUtc);
    }

    [Fact]
    public async Task Second_clock_in_is_409_shift_already_active()
    {
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);
        _factory.Time.Returns(Utc(2, 7, 0));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/shifts/clock-in", null, Ct)).StatusCode);

        _factory.Time.Returns(Utc(2, 7, 5));
        var second = await client.PostAsync("/api/shifts/clock-in", null, Ct);

        await ProblemAssert.IsProblemAsync(second, HttpStatusCode.Conflict, "SHIFT_ALREADY_ACTIVE");
        Assert.Single(await database.ShiftsOfAsync(employee));
    }

    [Fact]
    public async Task Concurrent_clock_ins_create_exactly_one_shift()
    {
        const int requests = 10;
        var employee = await database.AddEmployeeAsync();
        using var client = _factory.CreateClientFor(employee);
        // All requests get their time together and then race to insert.
        _factory.Time.ReturnsTogether(Utc(3, 7, 0), requests);

        var responses = await Task.WhenAll(Enumerable.Range(0, requests)
            .Select(_ => client.PostAsync("/api/shifts/clock-in", null, Ct)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            await ProblemAssert.IsProblemAsync(loser, HttpStatusCode.Conflict, "SHIFT_ALREADY_ACTIVE");
        }

        Assert.Single(await database.ShiftsOfAsync(employee));
    }

    [Fact]
    public async Task Time_service_failure_is_503_and_writes_nothing()
    {
        var employee = await database.AddEmployeeAsync();
        _factory.Time.Fails();
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-in", null, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.ServiceUnavailable, "TIME_SERVICE_UNAVAILABLE");
        Assert.Empty(await database.ShiftsOfAsync(employee));
    }

    [Fact]
    public async Task Clock_in_earlier_than_the_latest_clock_out_is_503_time_not_plausible()
    {
        var employee = await database.AddEmployeeAsync();
        await database.AddShiftAsync(employee, Utc(4, 7, 0), Utc(4, 15, 0));
        _factory.Time.Returns(Utc(4, 14, 59, 59, 999));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-in", null, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.ServiceUnavailable, "TIME_NOT_PLAUSIBLE");
        Assert.Single(await database.ShiftsOfAsync(employee));
    }

    [Fact]
    public async Task Clock_in_at_exactly_the_latest_clock_out_is_allowed()
    {
        var employee = await database.AddEmployeeAsync();
        await database.AddShiftAsync(employee, Utc(5, 7, 0), Utc(5, 15, 0));
        _factory.Time.Returns(Utc(5, 15, 0));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsync("/api/shifts/clock-in", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, (await database.ShiftsOfAsync(employee)).Count);
    }

    [Fact]
    public async Task Employee_id_and_timestamp_in_the_body_are_ignored()
    {
        var employee = await database.AddEmployeeAsync();
        var victim = await database.AddEmployeeAsync();
        _factory.Time.Returns(Utc(6, 7, 0));
        using var client = _factory.CreateClientFor(employee);

        var response = await client.PostAsJsonAsync(
            $"/api/shifts/clock-in?employeeId={victim.Id}",
            new { employeeId = victim.Id, clockInUtc = "2020-01-01T00:00:00Z", timestamp = "2020-01-01T00:00:00Z" },
            Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var row = Assert.Single(await database.ShiftsOfAsync(employee));
        Assert.Equal(Utc(6, 7, 0), row.ClockInUtc);
        Assert.Empty(await database.ShiftsOfAsync(victim));
    }

    public void Dispose() => _factory.Dispose();
}
