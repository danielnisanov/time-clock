using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TimeClock.Api.Auth;
using TimeClock.Api.Errors;

namespace TimeClock.Api.Shifts;

/// <summary>
/// Shift endpoints. The employee comes only from the validated token (CLAUDE.md rule 2): no
/// action takes an employee id or a time from the route, the query string or the body; a
/// body that is sent anyway is ignored. Protected by the fallback policy (Decision 11).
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

    /// <summary>Starts a shift at the authoritative time. 200, 409 SHIFT_ALREADY_ACTIVE, or 503.</summary>
    [HttpPost("clock-in")]
    public async Task<ActionResult<ShiftResponse>> ClockIn(CancellationToken cancellationToken) =>
        ToActionResult(await shifts.ClockInAsync(User.GetEmployeeId(), cancellationToken));

    /// <summary>Ends the active shift at the authoritative time. 200, 409 NO_ACTIVE_SHIFT, or 503.</summary>
    [HttpPost("clock-out")]
    public async Task<ActionResult<ShiftResponse>> ClockOut(CancellationToken cancellationToken) =>
        ToActionResult(await shifts.ClockOutAsync(User.GetEmployeeId(), cancellationToken));

    private ActionResult<ShiftResponse> ToActionResult(PunchResult result) => result.Error switch
    {
        null => result.Shift!,
        PunchError.ShiftAlreadyActive => this.ApiProblem(
            StatusCodes.Status409Conflict,
            ErrorCodes.ShiftAlreadyActive,
            "Shift already active",
            "You already have an active shift. Clock out first."),
        PunchError.NoActiveShift => this.ApiProblem(
            StatusCodes.Status409Conflict,
            ErrorCodes.NoActiveShift,
            "No active shift",
            "You have no active shift to clock out of."),
        PunchError.TimeNotPlausible => this.ApiProblem(
            StatusCodes.Status503ServiceUnavailable,
            ErrorCodes.TimeNotPlausible,
            "Time not plausible",
            "The official time is earlier than your last recorded punch. Nothing was recorded. Please try again."),
        _ => throw new InvalidOperationException($"Unhandled punch error {result.Error}."),
    };
}
