using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace TimeClock.Api.Data;

/// <summary>
/// Keeps <see cref="DateTimeKind.Utc"/> on time columns. SQL Server does not store the kind,
/// so values read back are marked as UTC. Writing a value whose kind is not UTC is rejected,
/// because it would mean a local or unspecified time reached the database.
/// </summary>
public sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => RequireUtc(value),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
{
    private static DateTime RequireUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc
            ? value
            : throw new InvalidOperationException(
                $"Only UTC times may be stored. Received a value with DateTimeKind.{value.Kind}.");
}
