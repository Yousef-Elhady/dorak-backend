namespace Dorak.Api.Common.Errors;

public class ApiException : Exception
{
    public int StatusCode { get; }
    public string Code { get; }
    public IReadOnlyDictionary<string, string[]>? Errors { get; }

    public ApiException(
        int statusCode,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        Errors = errors;
    }

    public static ApiException Validation(
        string message,
        IReadOnlyDictionary<string, string[]> errors,
        string code = "VALIDATION_ERROR") =>
        new(StatusCodes.Status400BadRequest, code, message, errors);

    public static ApiException Unauthorized(
        string message,
        string code = "UNAUTHORIZED") =>
        new(StatusCodes.Status401Unauthorized, code, message);

    public static ApiException Conflict(
        string message,
        string code,
        IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(StatusCodes.Status409Conflict, code, message, errors);

    public static ApiException NotFound(
        string message,
        string code = "NOT_FOUND") =>
        new(StatusCodes.Status404NotFound, code, message);
}
