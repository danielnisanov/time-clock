using Microsoft.EntityFrameworkCore;

namespace TimeClock.Api.Data;

/// <summary>
/// EF Core context for the Time Clock database. Entities, constraints and migrations
/// are added in plan 001 step 3.
/// </summary>
public class TimeClockDbContext(DbContextOptions<TimeClockDbContext> options) : DbContext(options)
{
}
