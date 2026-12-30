using System.ComponentModel.DataAnnotations;

namespace Dorak.Api.Features.Auth.Contracts;

public sealed record RegisterRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(120, MinimumLength = 1, ErrorMessage = "Name must be between 1 and 120 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email or phone identifier is required.")]
    [StringLength(256, ErrorMessage = "Identifier must not exceed 256 characters.")]
    public string Identifier { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters long.")]
    public string Password { get; init; } = string.Empty;

    [StringLength(256, ErrorMessage = "Email must not exceed 256 characters.")]
    public string? Email { get; init; }

    [StringLength(32, ErrorMessage = "Phone must not exceed 32 characters.")]
    public string? Phone { get; init; }
}

public sealed record LoginRequest
{
    [Required(ErrorMessage = "Email or phone identifier is required.")]
    public string Identifier { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    public string Password { get; init; } = string.Empty;
}

public sealed record RefreshRequest
{
    [Required(ErrorMessage = "Refresh token is required.")]
    public string RefreshToken { get; init; } = string.Empty;
}
