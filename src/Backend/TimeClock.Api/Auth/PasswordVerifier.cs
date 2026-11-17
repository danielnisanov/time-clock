using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using TimeClock.Api.Employees;

namespace TimeClock.Api.Auth;

/// <summary>
/// Verifies passwords with the ASP.NET Core password hasher. For an unknown user it verifies
/// against a dummy hash, so both paths pay the hashing cost. This equalizes timing only
/// approximately (the database lookup still differs); see Decision 11.
/// </summary>
public sealed class PasswordVerifier
{
    private readonly PasswordHasher<Employee> _hasher = new();
    private readonly Employee _dummyEmployee = new() { Username = string.Empty, DisplayName = string.Empty, PasswordHash = string.Empty };
    private readonly string _dummyHash;

    public PasswordVerifier(ILogger<PasswordVerifier> logger)
    {
        _logger = logger;
        _dummyHash = _hasher.HashPassword(_dummyEmployee, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    }

    private readonly ILogger<PasswordVerifier> _logger;

    public bool Verify(Employee? employee, string password)
    {
        if (employee is null)
        {
            _hasher.VerifyHashedPassword(_dummyEmployee, _dummyHash, password);
            return false;
        }

        try
        {
            var result = _hasher.VerifyHashedPassword(employee, employee.PasswordHash, password);
            // No rehash on SuccessRehashNeeded: there is no password-change flow in the MVP.
            return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
        }
        catch (FormatException)
        {
            _logger.LogWarning("Stored password hash of employee {EmployeeId} has an invalid format.", employee.Id);
            return false;
        }
    }
}
