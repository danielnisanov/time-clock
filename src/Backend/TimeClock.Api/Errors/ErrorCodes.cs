namespace TimeClock.Api.Errors;

/// <summary>
/// Stable, machine-readable error codes returned in the ProblemDetails "code" property
/// (Decision 10). Clients branch on these, never on title or detail text.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string Unauthenticated = "UNAUTHENTICATED";
    public const string NotFound = "NOT_FOUND";
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";
    public const string ShiftAlreadyActive = "SHIFT_ALREADY_ACTIVE";
    public const string NoActiveShift = "NO_ACTIVE_SHIFT";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string InternalError = "INTERNAL_ERROR";
    public const string TimeServiceUnavailable = "TIME_SERVICE_UNAVAILABLE";
    public const string TimeNotPlausible = "TIME_NOT_PLAUSIBLE";
}
