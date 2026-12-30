using Dorak.Api.Features.Auth.Entities;

namespace Dorak.Api.Features.Auth.Contracts;

public sealed record UserDto(
    Guid Id,
    string Name,
    string? Email,
    string? Phone,
    string? AvatarUrl,
    bool IsVerified,
    DateTime CreatedAt,
    DateTime UpdatedAt)
{
    public static UserDto FromEntity(User user) => new(
        user.Id,
        user.Name,
        user.Email,
        user.Phone,
        user.AvatarUrl,
        user.IsVerified,
        EnsureUtc(user.CreatedAt),
        EnsureUtc(user.UpdatedAt));

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}

public sealed record AuthTokensDto(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    int ExpiresIn);

public sealed record AuthResponse(
    UserDto User,
    AuthTokensDto Tokens);

public sealed record RefreshResponse(
    AuthTokensDto Tokens);

public sealed record ProfileResponse(
    UserDto User);
