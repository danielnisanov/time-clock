using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TimeClock.Api.Employees;
using TimeClock.Api.Shifts;

namespace TimeClock.Api.Data;

public sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable("Shifts", table => table.HasCheckConstraint(
            "CK_Shifts_ClockOutUtc_NotBeforeClockInUtc",
            "[ClockOutUtc] IS NULL OR [ClockOutUtc] >= [ClockInUtc]"));

        // datetime2(3): millisecond precision (plan 003). No default values: every time
        // value must come from the external time API (CLAUDE.md rule 1).
        builder.Property(s => s.ClockInUtc)
            .HasColumnType("datetime2(3)")
            .HasConversion<UtcDateTimeConverter>();
        builder.Property(s => s.ClockOutUtc)
            .HasColumnType("datetime2(3)")
            .HasConversion<UtcDateTimeConverter>();

        // Deleting an employee must never silently delete attendance data.
        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(s => s.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        // At most one active shift per employee, enforced by the database (Decision 2).
        // Concurrent clock-ins rely on this index; the losing request gets error 2601.
        builder.HasIndex(s => s.EmployeeId, "IX_Shifts_EmployeeId_Active")
            .IsUnique()
            .HasFilter("[ClockOutUtc] IS NULL");

        // Shift history and the latest-shift lookup. Also serves the foreign key.
        builder.HasIndex(s => new { s.EmployeeId, s.ClockInUtc }, "IX_Shifts_EmployeeId_ClockInUtc");
    }
}
