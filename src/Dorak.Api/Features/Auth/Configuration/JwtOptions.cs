namespace Dorak.Api.Features.Auth.Configuration;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "dorak-api";
    public string Audience { get; set; } = "dorak-client";
    public string SecretKey { get; set; } = string.Empty;
    public int AccessTokenExpirationSeconds { get; set; } = 900;
    public int RefreshTokenExpirationDays { get; set; } = 30;
}
