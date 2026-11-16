using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TimeClock.Api.Employees;

namespace TimeClock.Api.Data;

public sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees");

        builder.Property(e => e.Username).HasMaxLength(64);
        builder.Property(e => e.DisplayName).HasMaxLength(100);
        builder.Property(e => e.PasswordHash).HasMaxLength(256);

        builder.HasIndex(e => e.Username).IsUnique();
    }
}
