using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Shifts;

namespace TimeClock.Api.Tests;

/// <summary>
/// Shift invariants enforced by the database itself (Decision 2). Rows are inserted directly
/// through EF Core, so no application rule stands between the test and the database.
/// Times are fixed literals; tests never read the clock.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ShiftConstraintTests(SqlServerFixture fixture)
{
    private const int UniqueIndexViolation = 2601;
    private const int CheckConstraintViolation = 547;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTime Utc(int day, int hour, int minute) =>
        new(2026, 3, day, hour, minute, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Second_active_shift_for_same_employee_is_rejected_by_database()
    {
        var employee = await fixture.AddEmployeeAsync();
        await using (var db = fixture.CreateContext())
        {
            db.Shifts.Add(new Shift { EmployeeId = employee.Id, ClockInUtc = Utc(2, 7, 0) });
            await db.SaveChangesAsync(Ct);
        }

        await using var second = fixture.CreateContext();
        second.Shifts.Add(new Shift { EmployeeId = employee.Id, ClockInUtc = Utc(2, 7, 5) });

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync(Ct));
        var sqlException = Assert.IsType<SqlException>(exception.InnerException);
        Assert.Equal(UniqueIndexViolation, sqlException.Number);
    }

    [Fact]
    public async Task Active_shifts_for_different_employees_are_allowed()
    {
        var first = await fixture.AddEmployeeAsync();
        var second = await fixture.AddEmployeeAsync();

        await using var db = fixture.CreateContext();
        db.Shifts.Add(new Shift { EmployeeId = first.Id, ClockInUtc = Utc(3, 7, 0) });
        db.Shifts.Add(new Shift { EmployeeId = second.Id, ClockInUtc = Utc(3, 7, 0) });
        await db.SaveChangesAsync(Ct);

        Assert.Equal(2, await db.Shifts.CountAsync(
            s => (s.EmployeeId == first.Id || s.EmployeeId == second.Id) && s.ClockOutUtc == null, Ct));
    }

    [Fact]
    public async Task New_active_shift_is_allowed_after_previous_one_is_closed()
    {
        var employee = await fixture.AddEmployeeAsync();

        await using var db = fixture.CreateContext();
        db.Shifts.Add(new Shift { EmployeeId = employee.Id, ClockInUtc = Utc(4, 7, 0), ClockOutUtc = Utc(4, 15, 0) });
        db.Shifts.Add(new Shift { EmployeeId = employee.Id, ClockInUtc = Utc(5, 7, 0) });
        await db.SaveChangesAsync(Ct);

        Assert.Equal(2, await db.Shifts.CountAsync(s => s.EmployeeId == employee.Id, Ct));
    }

    [Fact]
    public async Task Clock_out_before_clock_in_is_rejected_by_database()
    {
        var employee = await fixture.AddEmployeeAsync();

        await using var db = fixture.CreateContext();
        db.Shifts.Add(new Shift { EmployeeId = employee.Id, ClockInUtc = Utc(6, 15, 0), ClockOutUtc = Utc(6, 7, 0) });

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        var sqlException = Assert.IsType<SqlException>(exception.InnerException);
        Assert.Equal(CheckConstraintViolation, sqlException.Number);
        Assert.Contains("CK_Shifts_ClockOutUtc_NotBeforeClockInUtc", sqlException.Message);
    }
}
