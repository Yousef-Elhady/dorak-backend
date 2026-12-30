using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Dorak.Api.Features.Auth.Services;

public enum IdentifierKind
{
    Email,
    Phone
}

public static partial class IdentifierNormalizer
{
    public static bool LooksLikeEmail(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains('@');

    public static bool TryNormalizeEmail(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > 256 || trimmed.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var atIndex = trimmed.IndexOf('@');
        if (atIndex <= 0 || atIndex != trimmed.LastIndexOf('@') || atIndex == trimmed.Length - 1)
        {
            return false;
        }

        var domain = trimmed[(atIndex + 1)..];
        if (!domain.Contains('.') || domain.StartsWith('.') || domain.EndsWith('.'))
        {
            return false;
        }

        try
        {
            var address = new MailAddress(trimmed);
            if (!string.Equals(address.Address, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch (FormatException)
        {
            return false;
        }

        normalized = trimmed.ToLowerInvariant();
        return true;
    }

    public static bool TryNormalizePhone(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = PhoneSeparatorsRegex().Replace(raw.Trim(), string.Empty);
        if (cleaned.Length == 0)
        {
            return false;
        }

        // Convert international 00 prefix to +
        if (cleaned.StartsWith("00", StringComparison.Ordinal))
        {
            cleaned = "+" + cleaned[2..];
        }

        // Normalize Egyptian local mobile format: 01XXXXXXXXX -> +201XXXXXXXXX
        if (EgyptianLocalMobileRegex().IsMatch(cleaned))
        {
            normalized = "+20" + cleaned[1..];
            return true;
        }

        // Normalize Egyptian mobile without leading +: 201XXXXXXXXX -> +201XXXXXXXXX
        if (EgyptianCountryWithoutPlusRegex().IsMatch(cleaned))
        {
            normalized = "+" + cleaned;
            return true;
        }

        // Standard E.164 format (+ followed by 7 to 15 digits, first digit 1-9)
        if (E164Regex().IsMatch(cleaned))
        {
            normalized = cleaned;
            return true;
        }

        return false;
    }

    public static bool TryNormalizeIdentifier(string? raw, out IdentifierKind kind, out string normalized)
    {
        if (LooksLikeEmail(raw ?? string.Empty))
        {
            kind = IdentifierKind.Email;
            return TryNormalizeEmail(raw, out normalized);
        }

        kind = IdentifierKind.Phone;
        return TryNormalizePhone(raw, out normalized);
    }

    [GeneratedRegex(@"[\s\-\(\)\.]")]
    private static partial Regex PhoneSeparatorsRegex();

    [GeneratedRegex(@"^01[0125]\d{8}$")]
    private static partial Regex EgyptianLocalMobileRegex();

    [GeneratedRegex(@"^201[0125]\d{8}$")]
    private static partial Regex EgyptianCountryWithoutPlusRegex();

    [GeneratedRegex(@"^\+[1-9]\d{6,14}$")]
    private static partial Regex E164Regex();
}
