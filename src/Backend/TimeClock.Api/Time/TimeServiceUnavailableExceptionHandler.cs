using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TimeClock.Api.Errors;

namespace TimeClock.Api.Time;

/// <summary>
/// Maps <see cref="TimeServiceUnavailableException"/> to 503 ProblemDetails with the stable
/// code TIME_SERVICE_UNAVAILABLE (Decisions 3 and 10). No internal details reach the client;
/// the reason was already logged by the provider.
/// </summary>
public sealed class TimeServiceUnavailableExceptionHandler(IProblemDetailsService problemDetailsService)
    : IExceptionHandler
{
    public const string ErrorCode = ErrorCodes.TimeServiceUnavailable;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not TimeServiceUnavailableException)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Time service unavailable",
                Detail = "The official time could not be obtained. Nothing was recorded. Please try again.",
                Extensions = { [ApiProblemDetails.CodeKey] = ErrorCode },
            },
        });
    }
}
