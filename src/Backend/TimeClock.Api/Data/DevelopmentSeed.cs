using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Employees;

namespace TimeClock.Api.Data;

/// <summary>
/// Seeds demo employees. Registered only in the Development environment (Program.cs) and run
/// by EF Core as part of applying migrations. Idempotent: existing usernames are skipped.
/// </summary>
public static class DevelopmentSeed
{
    // DEMO-ONLY CREDENTIALS FOR THE LOCAL DEVELOPMENT SETUP (CLAUDE.md rule 2).
    // Documented in README.md. Never create or use these accounts in any other environment.
    private static readonly (string Username, string DisplayName, string Password)[] DemoEmployees =
    [
        ("anna.keller", "Anna Keller", "Demo-Anna-2026!"),
        ("marco.rossi", "Marco Rossi", "Demo-Marco-2026!"),
        ("lea.meier", "Lea Meier", "Demo-Lea-2026!"),
    ];

    public static async Task SeedAsync(DbContext context, bool storeManagementPerformed, CancellationToken cancellationToken)
    {
        var employees = context.Set<Employee>();
        var hasher = new PasswordHasher<Employee>();

        foreach (var demo in DemoEmployees)
        {
            if (await employees.AnyAsync(e => e.Username == demo.Username, cancellationToken))
            {
                continue;
            }

            var employee = new Employee
            {
                Username = demo.Username,
                DisplayName = demo.DisplayName,
                PasswordHash = string.Empty,
            };
            employee.PasswordHash = hasher.HashPassword(employee, demo.Password);
            employees.Add(employee);
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
