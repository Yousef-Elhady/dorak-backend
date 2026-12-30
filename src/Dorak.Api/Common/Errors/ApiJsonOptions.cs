using System.Text.Json;

namespace Dorak.Api.Common.Errors;

public static class ApiJsonOptions
{
    public static JsonSerializerOptions Default { get; } = Create();

    public static JsonSerializerOptions Create() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    public static string NormalizeFieldKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return "request";
        }

        var cleaned = key.Trim();
        if (cleaned.StartsWith("$.", StringComparison.Ordinal))
        {
            cleaned = cleaned[2..];
        }
        else if (cleaned == "$")
        {
            return "request";
        }

        var segments = cleaned.Split('.', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            segments[i] = JsonNamingPolicy.SnakeCaseLower.ConvertName(segments[i]);
        }

        return string.Join('.', segments);
    }
}
