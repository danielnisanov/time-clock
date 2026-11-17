using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Data;
using TimeClock.Api.Time;

namespace TimeClock.Api.Shifts;

/// <summary>
/// Shift rules (Decision 12). Every query is scoped to one employee id, which callers take
/// only from the validated token.
/// </summary>
public sealed class ShiftService(TimeClockDbContext db)
{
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
}
