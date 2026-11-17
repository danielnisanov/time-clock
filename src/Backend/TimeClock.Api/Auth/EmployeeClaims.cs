using System.Globalization;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace TimeClock.Api.Auth;

public static class EmployeeClaims
{
    /// <summary>Reads the employee id from the "sub" claim of the validated token.</summary>
    public static bool TryGetEmployeeId(this ClaimsPrincipal principal, out int employeeId) =>
        int.TryParse(
            principal.FindFirstValue(JwtRegisteredClaimNames.Sub),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out employeeId);

    /// <summary>
    /// The employee id of the authenticated request. Identity comes only from the token
    /// (CLAUDE.md rule 2); token validation guarantees the claim exists and is valid.
    /// </summary>
    public static int GetEmployeeId(this ClaimsPrincipal principal) =>
        principal.TryGetEmployeeId(out var employeeId)
            ? employeeId
            : throw new InvalidOperationException("The authenticated principal has no valid employee id.");
}
