using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TimeClock.Api.Auth;

namespace TimeClock.Api.Shifts;

/// <summary>
/// Shift endpoints. The employee comes only from the validated token (CLAUDE.md rule 2): no
/// action takes an employee id or a time from the route, the query string or the body.
/// Protected by the fallback policy (Decision 11).
/// </summary>
[ApiController]
[Route("api/shifts")]
public sealed class ShiftsController(ShiftService shifts) : ControllerBase
{
    /// <summary>The active shift, or an empty state. Always 200.</summary>
    [HttpGet("current")]
    public Task<CurrentShiftResponse> Current(CancellationToken cancellationToken) =>
        shifts.GetCurrentAsync(User.GetEmployeeId(), cancellationToken);

    /// <summary>The employee's own shifts, newest first.</summary>
    [HttpGet]
    public Task<ShiftPageResponse> List(
        [FromQuery, Range(1, 1_000_000)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        shifts.GetPageAsync(User.GetEmployeeId(), page, pageSize, cancellationToken);
}
