using Dorak.Api.Common.Errors;
using Dorak.Api.Common.Persistence;
using Dorak.Api.Features.Auth.Contracts;
using Dorak.Api.Features.Auth.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Dorak.Api.Features.Auth.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<RefreshResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken = default);
    Task<ProfileResponse> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class AuthService : IAuthService
{
    private readonly DorakDbContext _dbContext;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly TimeProvider _timeProvider;

    public AuthService(
        DorakDbContext dbContext,
        IPasswordHasher<User> passwordHasher,
        ITokenService tokenService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _timeProvider = timeProvider;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var validationErrors = new Dictionary<string, List<string>>();

        var trimmedName = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            AddError(validationErrors, "name", "Name is required.");
        }

        if (string.IsNullOrEmpty(request.Password) || request.Password.Length < 8)
        {
            AddError(validationErrors, "password", "Password must be at least 8 characters long.");
        }

        string? normalizedEmail = null;
        string? normalizedPhone = null;

        if (!IdentifierNormalizer.TryNormalizeIdentifier(request.Identifier, out var identifierKind, out var normalizedIdentifier))
        {
            AddError(validationErrors, "identifier", "Identifier must be a valid email address or phone number.");
        }
        else if (identifierKind == IdentifierKind.Email)
        {
            normalizedEmail = normalizedIdentifier;
        }
        else
        {
            normalizedPhone = normalizedIdentifier;
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            if (!IdentifierNormalizer.TryNormalizeEmail(request.Email, out var parsedEmail))
            {
                AddError(validationErrors, "email", "Email address is not valid.");
            }
            else if (normalizedEmail is not null && !string.Equals(normalizedEmail, parsedEmail, StringComparison.Ordinal))
            {
                AddError(validationErrors, "email", "Email must match the email provided in identifier.");
            }
            else
            {
                normalizedEmail = parsedEmail;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Phone))
        {
            if (!IdentifierNormalizer.TryNormalizePhone(request.Phone, out var parsedPhone))
            {
                AddError(validationErrors, "phone", "Phone number is not valid. Use E.164 format (e.g. +201012345678).");
            }
            else if (normalizedPhone is not null && !string.Equals(normalizedPhone, parsedPhone, StringComparison.Ordinal))
            {
                AddError(validationErrors, "phone", "Phone must match the phone number provided in identifier.");
            }
            else
            {
                normalizedPhone = parsedPhone;
            }
        }

        if (validationErrors.Count > 0)
        {
            throw ApiException.Validation(
                "One or more validation errors occurred.",
                validationErrors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray()));
        }

        var emailExists = normalizedEmail is not null &&
            await _dbContext.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);

        var phoneExists = normalizedPhone is not null &&
            await _dbContext.Users.AnyAsync(u => u.Phone == normalizedPhone, cancellationToken);

        if (emailExists || phoneExists)
        {
            var conflictErrors = new Dictionary<string, string[]>
            {
                ["identifier"] = ["Email or phone is already registered."]
            };

            if (emailExists)
            {
                conflictErrors["email"] = ["Email is already registered."];
            }

            if (phoneExists)
            {
                conflictErrors["phone"] = ["Phone number is already registered."];
            }

            throw ApiException.Conflict(
                "Email or phone is already registered.",
                "USER_ALREADY_EXISTS",
                conflictErrors);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = trimmedName,
            Email = normalizedEmail,
            Phone = normalizedPhone,
            AvatarUrl = null,
            IsVerified = false,
            CreatedAt = now,
            UpdatedAt = now
        };

        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        var tokens = IssueTokens(user, now);

        _dbContext.Users.Add(user);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new AuthResponse(UserDto.FromEntity(user), tokens);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        if (!IdentifierNormalizer.TryNormalizeIdentifier(request.Identifier, out var kind, out var normalized))
        {
            throw ApiException.Unauthorized("Invalid credentials", "INVALID_CREDENTIALS");
        }

        var user = kind == IdentifierKind.Email
            ? await _dbContext.Users.SingleOrDefaultAsync(u => u.Email == normalized, cancellationToken)
            : await _dbContext.Users.SingleOrDefaultAsync(u => u.Phone == normalized, cancellationToken);

        if (user is null)
        {
            throw ApiException.Unauthorized("Invalid credentials", "INVALID_CREDENTIALS");
        }

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            throw ApiException.Unauthorized("Invalid credentials", "INVALID_CREDENTIALS");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
            user.UpdatedAt = now;
        }

        var tokens = IssueTokens(user, now);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new AuthResponse(UserDto.FromEntity(user), tokens);
    }

    public async Task<RefreshResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken = default)
    {
        var rawToken = request.RefreshToken.Trim();
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw ApiException.Unauthorized("Invalid or expired refresh token.", "INVALID_REFRESH_TOKEN");
        }

        var tokenHash = _tokenService.HashRefreshToken(rawToken);
        var storedToken = await _dbContext.RefreshTokens
            .Include(rt => rt.User)
            .SingleOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (storedToken is null)
        {
            throw ApiException.Unauthorized("Invalid or expired refresh token.", "INVALID_REFRESH_TOKEN");
        }

        if (storedToken.IsRevoked)
        {
            throw ApiException.Unauthorized("Refresh token has been revoked.", "REFRESH_TOKEN_REVOKED");
        }

        if (storedToken.ExpiresAt <= now)
        {
            throw ApiException.Unauthorized("Refresh token has expired.", "REFRESH_TOKEN_EXPIRED");
        }

        var (accessToken, expiresIn) = _tokenService.GenerateAccessToken(storedToken.User);
        var nextRefreshToken = _tokenService.GenerateRefreshToken();

        storedToken.RevokedAt = now;
        storedToken.ReplacedByTokenHash = nextRefreshToken.TokenHash;

        _dbContext.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = storedToken.UserId,
            TokenHash = nextRefreshToken.TokenHash,
            ExpiresAt = nextRefreshToken.ExpiresAt,
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new RefreshResponse(new AuthTokensDto(
            AccessToken: accessToken,
            RefreshToken: nextRefreshToken.PlainTextToken,
            TokenType: "Bearer",
            ExpiresIn: expiresIn));
    }

    public async Task<ProfileResponse> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            throw ApiException.Unauthorized("Authenticated user was not found.", "UNAUTHORIZED");
        }

        return new ProfileResponse(UserDto.FromEntity(user));
    }

    private AuthTokensDto IssueTokens(User user, DateTime now)
    {
        var (accessToken, expiresIn) = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();

        _dbContext.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshToken.TokenHash,
            ExpiresAt = refreshToken.ExpiresAt,
            CreatedAt = now
        });

        return new AuthTokensDto(
            AccessToken: accessToken,
            RefreshToken: refreshToken.PlainTextToken,
            TokenType: "Bearer",
            ExpiresIn: expiresIn);
    }

    private static void AddError(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var list))
        {
            list = [];
            errors[field] = list;
        }

        list.Add(message);
    }
}
