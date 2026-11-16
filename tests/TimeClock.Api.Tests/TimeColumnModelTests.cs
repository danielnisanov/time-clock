using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace TimeClock.Api.Tests;

/// <summary>
/// Guards the time-source rule at the schema level: no time column may get its value from
/// the database (CLAUDE.md rule 1), and all time columns use datetime2(3) (plan 003).
/// Inspects the EF Core design-time model, which is what migrations are generated from.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class TimeColumnModelTests(SqlServerFixture fixture)
{
    [Fact]
    public void Time_columns_are_datetime2_3_without_database_default()
    {
        using var db = fixture.CreateContext();
        var model = db.GetService<IDesignTimeModel>().Model;

        var timeProperties = model.GetEntityTypes()
            .SelectMany(entity => entity.GetProperties())
            .Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)
                || p.ClrType == typeof(DateTimeOffset) || p.ClrType == typeof(DateTimeOffset?))
            .ToList();

        Assert.Equal(["ClockInUtc", "ClockOutUtc"], timeProperties.Select(p => p.Name).Order());
        // Checks the configured annotations that migrations are generated from. GetDefaultValue()
        // is not used because it reports the CLR default for non-nullable properties even when
        // no database default is configured.
        Assert.All(timeProperties, p =>
        {
            Assert.Null(p.FindAnnotation(RelationalAnnotationNames.DefaultValueSql));
            Assert.Null(p.FindAnnotation(RelationalAnnotationNames.DefaultValue));
            Assert.Null(p.FindAnnotation(RelationalAnnotationNames.ComputedColumnSql));
            Assert.Equal(ValueGenerated.Never, p.ValueGenerated);
            Assert.Equal("datetime2(3)", p.GetColumnType());
        });
    }
}
