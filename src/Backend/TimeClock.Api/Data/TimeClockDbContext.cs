using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Employees;
using TimeClock.Api.Shifts;

namespace TimeClock.Api.Data;

/// <summary>EF Core context for the Time Clock database.</summary>
public class TimeClockDbContext(DbContextOptions<TimeClockDbContext> options) : DbContext(options)
{
    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<Shift> Shifts => Set<Shift>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TimeClockDbContext).Assembly);
}
