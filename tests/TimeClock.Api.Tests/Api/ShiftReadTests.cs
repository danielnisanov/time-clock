using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TimeClock.Api.Employees;
using TimeClock.Api.Shifts;

namespace TimeClock.Api.Tests.Api;

/// <summary>GET /api/shifts/current and GET /api/shifts (Decision 12). Rows are inserted directly.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ShiftReadTests(SqlServerFixture database) : IDisposable
{
    private readonly ApiFactory _factory = new(database.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTime Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private async Task AddShiftAsync(Employee employee, DateTime clockInUtc, DateTime? clockOutUtc)
    {
        await using var db = database.CreateContext();
        db.Shifts.Add(new Shift { EmployeeId = employee.Id, ClockInUtc = clockInUtc, ClockOutUtc = clockOutUtc });
        await db.SaveChangesAsync(Ct);
    }

    private async Task<JsonElement> GetJsonAsync(Employee employee, string path)
    {
        using var client = _factory.CreateClientFor(employee);
        var response = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    [Fact]
    public async Task Current_is_an_empty_state_without_an_active_shift()
    {
        var employee = await database.AddEmployeeAsync();
        await AddShiftAsync(employee, Utc(2026, 3, 2, 7, 0), Utc(2026, 3, 2, 15, 0));

        var current = await GetJsonAsync(employee, "/api/shifts/current");

        Assert.False(current.GetProperty("active").GetBoolean());
        Assert.Equal(JsonValueKind.Null, current.GetProperty("shift").ValueKind);
    }

    [Fact]
    public async Task Current_returns_the_active_shift_without_duration()
    {
        var employee = await database.AddEmployeeAsync();
        await AddShiftAsync(employee, Utc(2026, 3, 2, 7, 0), Utc(2026, 3, 2, 15, 0));
        await AddShiftAsync(employee, Utc(2026, 3, 3, 7, 0), null);

        var current = await GetJsonAsync(employee, "/api/shifts/current");

        Assert.True(current.GetProperty("active").GetBoolean());
        var shift = current.GetProperty("shift");
        Assert.Equal("2026-03-03T07:00:00.000Z", shift.GetProperty("clockInUtc").GetString());
        Assert.Equal("2026-03-03T08:00:00.000+01:00", shift.GetProperty("clockInZurich").GetString());
        Assert.Equal(JsonValueKind.Null, shift.GetProperty("clockOutUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, shift.GetProperty("clockOutZurich").ValueKind);
        Assert.Equal(JsonValueKind.Null, shift.GetProperty("durationSeconds").ValueKind);
    }

    [Theory]
    // Fall back 2026-10-25: both local times read 02:30, one hour apart in UTC.
    [InlineData("2026-10-25T00:30:00Z", "2026-10-25T01:30:00Z", "2026-10-25T02:30:00.000+02:00", "2026-10-25T02:30:00.000+01:00", 3600)]
    // Spring forward 2026-03-29: local clock jumps from 01:30 to 03:30, one hour in UTC.
    [InlineData("2026-03-29T00:30:00Z", "2026-03-29T01:30:00Z", "2026-03-29T01:30:00.000+01:00", "2026-03-29T03:30:00.000+02:00", 3600)]
    // Crossing midnight (winter): 23:30 to 07:15 local, 7 h 45 min.
    [InlineData("2026-01-15T22:30:00Z", "2026-01-16T06:15:00Z", "2026-01-15T23:30:00.000+01:00", "2026-01-16T07:15:00.000+01:00", 27900)]
    // Crossing midnight and the fall-back transition in one shift: 22:00+02:00 to 07:00+01:00 is
    // 9 h on the wall clock but 10 h in UTC.
    [InlineData("2026-10-24T20:00:00Z", "2026-10-25T06:00:00Z", "2026-10-24T22:00:00.000+02:00", "2026-10-25T07:00:00.000+01:00", 36000)]
    // Crossing midnight (summer).
    [InlineData("2026-07-15T21:00:00Z", "2026-07-16T05:00:00.250Z", "2026-07-15T23:00:00.000+02:00", "2026-07-16T07:00:00.250+02:00", 28800)]
    public async Task Zurich_display_and_duration_are_derived_from_utc(
        string clockInUtc, string clockOutUtc, string expectedInZurich, string expectedOutZurich, long expectedSeconds)
    {
        var employee = await database.AddEmployeeAsync();
        static DateTime Parse(string value) => DateTime.Parse(value, null, System.Globalization.DateTimeStyles.AdjustToUniversal);
        await AddShiftAsync(employee, Parse(clockInUtc), Parse(clockOutUtc));

        var page = await GetJsonAsync(employee, "/api/shifts");

        var shift = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(expectedInZurich, shift.GetProperty("clockInZurich").GetString());
        Assert.Equal(expectedOutZurich, shift.GetProperty("clockOutZurich").GetString());
        Assert.Equal(expectedSeconds, shift.GetProperty("durationSeconds").GetInt64());
    }

    [Fact]
    public async Task History_is_newest_first_with_paging()
    {
        var employee = await database.AddEmployeeAsync();
        for (var day = 1; day <= 5; day++)
        {
            await AddShiftAsync(employee, Utc(2026, 4, day, 7, 0), Utc(2026, 4, day, 15, 0));
        }

        var first = await GetJsonAsync(employee, "/api/shifts?page=1&pageSize=2");
        var third = await GetJsonAsync(employee, "/api/shifts?page=3&pageSize=2");

        Assert.Equal(5, first.GetProperty("totalCount").GetInt32());
        Assert.Equal(
            ["2026-04-05T07:00:00.000Z", "2026-04-04T07:00:00.000Z"],
            first.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("clockInUtc").GetString()));
        Assert.Equal(
            ["2026-04-01T07:00:00.000Z"],
            third.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("clockInUtc").GetString()));
    }

    [Fact]
    public async Task Largest_allowed_page_is_an_empty_page()
    {
        var employee = await database.AddEmployeeAsync();
        await AddShiftAsync(employee, Utc(2026, 4, 1, 7, 0), Utc(2026, 4, 1, 15, 0));

        // The upper bound keeps (page - 1) * pageSize far from int overflow.
        var page = await GetJsonAsync(employee, "/api/shifts?page=1000000&pageSize=100");

        Assert.Empty(page.GetProperty("items").EnumerateArray());
        Assert.Equal(1, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(1000000, page.GetProperty("page").GetInt32());
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=abc")]
    [InlineData("page=1000001")]
    [InlineData("page=2147483647&pageSize=100")]
    public async Task Invalid_paging_is_400_validation_failed(string query)
    {
        using var client = _factory.CreateClientFor(await database.AddEmployeeAsync());

        var response = await client.GetAsync("/api/shifts?" + query, Ct);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task An_employee_never_sees_another_employees_shifts()
    {
        var owner = await database.AddEmployeeAsync();
        var other = await database.AddEmployeeAsync();
        await AddShiftAsync(owner, Utc(2026, 5, 4, 7, 0), Utc(2026, 5, 4, 15, 0));
        await AddShiftAsync(owner, Utc(2026, 5, 5, 7, 0), null);

        var page = await GetJsonAsync(other, "/api/shifts");
        var current = await GetJsonAsync(other, "/api/shifts/current");
        // Query parameters cannot widen the scope either.
        var withEmployeeId = await GetJsonAsync(other, $"/api/shifts?employeeId={owner.Id}");

        Assert.Equal(0, page.GetProperty("totalCount").GetInt32());
        Assert.False(current.GetProperty("active").GetBoolean());
        Assert.Equal(0, withEmployeeId.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Shift_endpoints_require_a_token()
    {
        using var client = _factory.CreateClient();

        await ProblemAssert.IsProblemAsync(await client.GetAsync("/api/shifts/current", Ct), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await ProblemAssert.IsProblemAsync(await client.GetAsync("/api/shifts", Ct), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    public void Dispose() => _factory.Dispose();
}
