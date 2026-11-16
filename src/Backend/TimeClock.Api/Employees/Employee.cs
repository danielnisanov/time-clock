namespace TimeClock.Api.Employees;

/// <summary>An employee who can log in and clock in and out.</summary>
public class Employee
{
    public int Id { get; set; }

    /// <summary>Login name. Unique; comparison is case-insensitive under the default collation.</summary>
    public required string Username { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>Salted, iterated hash from ASP.NET Core's password hasher. Never the password itself.</summary>
    public required string PasswordHash { get; set; }
}
