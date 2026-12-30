using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Dorak.Api.Features.Auth.Configuration;
using Dorak.Api.Features.Auth.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Dorak.Api.Features.Auth.Services;

public sealed record GeneratedRefreshToken(
    string PlainTextToken,
    string TokenHash,
    DateTime ExpiresAt);

public interface ITokenService
{
    (string AccessToken, int ExpiresInSeconds) GenerateAccessToken(User user);
    GeneratedRefreshToken GenerateRefreshToken();
    string HashRefreshToken(string plainTextToken);
}

public sealed class TokenService : ITokenService
{
    private readonly JwtOptions _jwtOptions;
    private readonly TimeProvider _timeProvider;
    private readonly SigningCredentials _signingCredentials;

    public TokenService(IOptions<JwtOptions> jwtOptions, TimeProvider timeProvider)
    {
        _jwtOptions = jwtOptions.Value;
        _timeProvider = timeProvider;

        var keyBytes = Encoding.UTF8.GetBytes(_jwtOptions.SecretKey);
        var securityKey = new SymmetricSecurityKey(keyBytes);
        _signingCredentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);
    }

    public (string AccessToken, int ExpiresInSeconds) GenerateAccessToken(User user)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var expiresAt = now.AddSeconds(_jwtOptions.AccessTokenExpirationSeconds);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Name, user.Name)
        };

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Email, user.Email));
        }

        if (!string.IsNullOrWhiteSpace(user.Phone))
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.PhoneNumber, user.Phone));
        }

        var token = new JwtSecurityToken(
            issuer: _jwtOptions.Issuer,
            audience: _jwtOptions.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: _signingCredentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        return (accessToken, _jwtOptions.AccessTokenExpirationSeconds);
    }

    public GeneratedRefreshToken GenerateRefreshToken()
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        var plainText = Base64UrlEncoder.Encode(randomBytes);
        var hash = HashRefreshToken(plainText);
        var expiresAt = _timeProvider.GetUtcNow().UtcDateTime.AddDays(_jwtOptions.RefreshTokenExpirationDays);

        return new GeneratedRefreshToken(plainText, hash, expiresAt);
    }

    public string HashRefreshToken(string plainTextToken)
    {
        var bytes = Encoding.UTF8.GetBytes(plainTextToken);
        var hashBytes = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hashBytes);
    }
}
