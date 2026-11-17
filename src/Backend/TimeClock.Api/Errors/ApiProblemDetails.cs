using Microsoft.AspNetCore.Mvc;

namespace TimeClock.Api.Errors;

/// <summary>
/// One place that makes every error a ProblemDetails response with a "code" (Decision 10).
/// Framework-generated errors (status code pages, model validation, unhandled exceptions)
/// get the default code for their status; specific codes are set where the error arises.
/// </summary>
public static class ApiProblemDetails
{
    public const string CodeKey = "code";

    public static void Configure(ProblemDetailsOptions options) =>
        options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            var status = problem.Status ?? context.HttpContext.Response.StatusCode;

            problem.Extensions.TryAdd(CodeKey, DefaultCode(status));

            if (status == StatusCodes.Status500InternalServerError)
            {
                // Never expose exception details.
                problem.Title = "Internal error";
                problem.Detail = "An unexpected error occurred.";
            }
        };

    public static string DefaultCode(int status) => status switch
    {
        StatusCodes.Status400BadRequest => ErrorCodes.ValidationFailed,
        StatusCodes.Status401Unauthorized => ErrorCodes.Unauthenticated,
        StatusCodes.Status404NotFound => ErrorCodes.NotFound,
        StatusCodes.Status405MethodNotAllowed => ErrorCodes.MethodNotAllowed,
        StatusCodes.Status415UnsupportedMediaType => ErrorCodes.UnsupportedMediaType,
        StatusCodes.Status500InternalServerError => ErrorCodes.InternalError,
        _ => $"HTTP_{status}",
    };

    /// <summary>Returns a ProblemDetails result with a specific code from a controller action.</summary>
    public static ObjectResult ApiProblem(
        this ControllerBase controller, int statusCode, string code, string title, string detail)
    {
        var result = controller.Problem(detail: detail, statusCode: statusCode, title: title);
        ((ProblemDetails)result.Value!).Extensions[CodeKey] = code;
        return result;
    }
}
