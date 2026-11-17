using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Employees;
using TimeClock.Api.Shifts;

namespace TimeClock.Api.Tests.Api;

internal static class ShiftTestData
{
    public static DateTime Utc(int day, int hour, int minute, int second = 0, int millisecond = 0) =>
        new(2026, 6, day, hour, minute, second, millisecond, DateTimeKind.Utc);

    public static async Task<Shift> AddShiftAsync(
        this SqlServerFixture database, Employee employee, DateTime clockInUtc, DateTime? clockOutUtc)
    {
        await using var db = database.CreateContext();
        var shift = new Shift { EmployeeId = employee.Id, ClockInUtc = clockInUtc, ClockOutUtc = clockOutUtc };
        db.Shifts.Add(shift);
        await db.SaveChangesAsync();
        return shift;
    }

    public static async Task<List<Shift>> ShiftsOfAsync(this SqlServerFixture database, Employee employee)
    {
        await using var db = database.CreateContext();
        return await db.Shifts.AsNoTracking()
            .Where(s => s.EmployeeId == employee.Id)
            .OrderBy(s => s.ClockInUtc)
            .ToListAsync();
    }
}
