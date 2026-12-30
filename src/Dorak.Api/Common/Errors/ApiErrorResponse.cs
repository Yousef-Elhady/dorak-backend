using System.Text.Json.Serialization;

namespace Dorak.Api.Common.Errors;

public sealed record ApiErrorResponse(
    string Message,
    string Code,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string, string[]>? Errors = null);
