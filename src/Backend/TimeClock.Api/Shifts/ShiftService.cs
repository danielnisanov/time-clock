using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Data;
using TimeClock.Api.Time;

namespace TimeClock.Api.Shifts;

public enum PunchError
{
    ShiftAlreadyActive,
    NoActiveShift,
    TimeNotPlausible,
}

/// <summary>Outcome of a clock-in or clock-out: the shift, or the business rule that rejected it.</summary>
public sealed record PunchResult(ShiftResponse? Shift, PunchError? Error);

/// <summary>
/// Shift rules (Decision 12). Every query is scoped to one employee id, which callers take
/// only from the validated token. Recorded times come only from <see cref="IAuthoritativeTimeProvider"/>.
/// </summary>
public sealed class ShiftService(TimeClockDbContext db, IAuthoritativeTimeProvider time, ILogger<ShiftService> logger)
{
    private const string ActiveShiftIndex = "IX_Shifts_EmployeeId_Active";

    private readonly TimeZoneInfo _zurich = ZurichTimeZone.Load();

    public async Task<CurrentShiftResponse> GetCurrentAsync(int employeeId, CancellationToken cancellationToken)
    {
        var active = await db.Shifts.AsNoTracking()
            .SingleOrDefaultAsync(s => s.EmployeeId == employeeId && s.ClockOutUtc == null, cancellationToken);

        return active is null
            ? new CurrentShiftResponse(false, null)
            : new CurrentShiftResponse(true, ShiftResponse.From(active, _zurich));
    }

    public async Task<ShiftPageResponse> GetPageAsync(int employeeId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var own = db.Shifts.AsNoTracking().Where(s => s.EmployeeId == employeeId);

        var totalCount = await own.CountAsync(cancellationToken);
        var items = await own
            .OrderByDescending(s => s.ClockInUtc)
            .ThenByDescending(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new ShiftPageResponse(
            items.Select(s => ShiftResponse.From(s, _zurich)).ToList(), page, pageSize, totalCount);
    }

    public async Task<PunchResult> ClockInAsync(int employeeId, CancellationToken cancellationToken)
    {
        // 1. Authoritative time first. If it fails, TimeServiceUnavailableException becomes
        //    503 TIME_SERVICE_UNAVAILABLE and nothing has been written.
        var nowUtc = await time.GetCurrentUtcAsync(cancellationToken);

        // 2. Plausibility: compares two values from the time API, no local clock (Decision 12).
        if (await IsEarlierThanLatestPunchAsync(employeeId, nowUtc, cancellationToken))
        {
            return new PunchResult(null, PunchError.TimeNotPlausible);
        }

        // 3. Insert. The unique filtered index is the authority on "one active shift"; a
        //    concurrent loser gets error 2601 and a 409, not a check in code that could race.
        var shift = new Shift { EmployeeId = employeeId, ClockInUtc = nowUtc };
        db.Shifts.Add(shift);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsActiveShiftIndexViolation(ex))
        {
            db.ChangeTracker.Clear();
            return new PunchResult(null, PunchError.ShiftAlreadyActive);
        }

        logger.LogInformation("Employee {EmployeeId} clocked in, shift {ShiftId}.", employeeId, shift.Id);
        return new PunchResult(ShiftResponse.From(shift, _zurich), null);
    }

    public async Task<PunchResult> ClockOutAsync(int employeeId, CancellationToken cancellationToken)
    {
        // 1. Authoritative time first (same 503 rule as clock-in; nothing changed on failure).
        var nowUtc = await time.GetCurrentUtcAsync(cancellationToken);

        // 2. One conditional UPDATE. "ClockOutUtc IS NULL" lets exactly one of several
        //    concurrent requests win; "ClockInUtc <= now" keeps the plausibility check atomic.
        var updated = await db.Shifts
            .Where(s => s.EmployeeId == employeeId && s.ClockOutUtc == null && s.ClockInUtc <= nowUtc)
            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.ClockOutUtc, nowUtc), cancellationToken);

        if (updated == 0)
        {
            // Nothing changed. Either there is no active shift (or a concurrent request closed
            // it first), or the active shift started later than the authoritative time.
            var hasActiveShift = await db.Shifts
                .AnyAsync(s => s.EmployeeId == employeeId && s.ClockOutUtc == null, cancellationToken);
            if (!hasActiveShift)
            {
                return new PunchResult(null, PunchError.NoActiveShift);
            }

            logger.LogWarning(
                "Rejected implausible authoritative time {NowUtc:O} for employee {EmployeeId}: earlier than the active shift's clock-in.",
                nowUtc, employeeId);
            return new PunchResult(null, PunchError.TimeNotPlausible);
        }

        // The provider floors to whole milliseconds, so the value matches datetime2(3) exactly.
        var shift = await db.Shifts.AsNoTracking()
            .Where(s => s.EmployeeId == employeeId && s.ClockOutUtc == nowUtc)
            .OrderByDescending(s => s.ClockInUtc)
            .FirstAsync(cancellationToken);

        logger.LogInformation("Employee {EmployeeId} clocked out, shift {ShiftId}.", employeeId, shift.Id);
        return new PunchResult(ShiftResponse.From(shift, _zurich), null);
    }

    private async Task<bool> IsEarlierThanLatestPunchAsync(int employeeId, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var latestUtc = await db.Shifts
            .Where(s => s.EmployeeId == employeeId)
            .MaxAsync(s => (DateTime?)(s.ClockOutUtc ?? s.ClockInUtc), cancellationToken);

        if (latestUtc is { } latest && nowUtc < latest)
        {
            logger.LogWarning(
                "Rejected implausible authoritative time {NowUtc:O} for employee {EmployeeId}: earlier than the latest recorded punch {LatestUtc:O}.",
                nowUtc, employeeId, latest);
            return true;
        }

        return false;
    }

    private static bool IsActiveShiftIndexViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 } sqlException
        && sqlException.Message.Contains(ActiveShiftIndex, StringComparison.Ordinal);
}
