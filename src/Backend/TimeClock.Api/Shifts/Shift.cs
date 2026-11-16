namespace TimeClock.Api.Shifts;

/// <summary>
/// One shift of one employee. A shift with <see cref="ClockOutUtc"/> equal to null is active.
/// Both times are UTC instants obtained from the external time API, never from a local clock.
/// </summary>
public class Shift
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    public DateTime ClockInUtc { get; set; }

    public DateTime? ClockOutUtc { get; set; }
}
