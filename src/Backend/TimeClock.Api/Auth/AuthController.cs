using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimeClock.Api.Data;
using TimeClock.Api.Errors;

namespace TimeClock.Api.Auth;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    TimeClockDbContext db, PasswordVerifier passwordVerifier, TokenService tokenService, ILogger<AuthController> logger)
    : ControllerBase
{
    /// <summary>
    /// Exchanges credentials for a token. Unknown user and wrong password give the same
    /// response (no user enumeration). Neither the password, the token, nor the submitted
    /// username is logged (a password typed into the username field must not reach the logs).
    /// </summary>
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        // [ApiController] has already validated that both fields are present.
        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(e => e.Username == request.Username, cancellationToken);

        if (!passwordVerifier.Verify(employee, request.Password!))
        {
            logger.LogInformation("Login failed.");
            return this.ApiProblem(
                StatusCodes.Status401Unauthorized,
                ErrorCodes.InvalidCredentials,
                "Invalid credentials",
                "The username or password is incorrect.");
        }

        var token = tokenService.Issue(employee!);
        logger.LogInformation("Login succeeded for employee {EmployeeId}.", employee!.Id);
        return new LoginResponse(token.AccessToken, "Bearer", token.ExpiresAtUtc, employee.DisplayName);
    }
}
