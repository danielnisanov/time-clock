using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;
using TimeClock.Api.Data;
using TimeClock.Api.Employees;

namespace TimeClock.Api.Tests;

/// <summary>
/// Groups the tests that need SQL Server. Only these tests start the container, so unit
/// tests (for example the time provider tests) run without Docker.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}

/// <summary>
/// One SQL Server container per test run (Decision 7). The schema is created by applying the
/// real EF Core migrations, so tests prove what the migrations put into the database.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // Same image as docker-compose.yml.
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU28-ubuntu-22.04").Build();

    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        _connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "TimeClockTests",
        }.ConnectionString;

        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public string ConnectionString => _connectionString;

    /// <summary>Connection string for a separate database on the same server (created on first use).</summary>
    public string ConnectionStringFor(string database) =>
        new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = database }.ConnectionString;

    public TimeClockDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<TimeClockDbContext>().UseSqlServer(_connectionString).Options);

    /// <summary>
    /// Adds an employee with a unique username, so tests never share rows. With a password,
    /// the hash is a real ASP.NET Core password hash.
    /// </summary>
    public async Task<Employee> AddEmployeeAsync(string? password = null)
    {
        await using var db = CreateContext();
        var employee = new Employee
        {
            Username = $"test-{Guid.NewGuid():N}",
            DisplayName = "Test Employee",
            PasswordHash = "not-a-real-hash",
        };
        if (password is not null)
        {
            employee.PasswordHash = new PasswordHasher<Employee>().HashPassword(employee, password);
        }

        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee;
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
