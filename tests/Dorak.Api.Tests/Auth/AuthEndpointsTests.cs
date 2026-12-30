using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Dorak.Api.Common.Persistence;
using Dorak.Api.Features.Auth.Services;
using Dorak.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Dorak.Api.Tests.Auth;

public sealed class AuthEndpointsTests : IAsyncLifetime
{
    private readonly DorakApiFactory _factory = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        _client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Register_WithEmailAndPhone_Returns201WithSnakeCaseContractAndHashesRefreshToken()
    {
        var payload = new
        {
            name = "Yousef Ahmed",
            identifier = "Yousef@Example.com",
            password = "StrongPassword1!",
            email = "Yousef@Example.com",
            phone = "+201012345678"
        };

        var response = await _client.PostAsJsonAsync("/auth/register", payload);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        var user = root.GetProperty("user");
        Assert.True(Guid.TryParse(user.GetProperty("id").GetString(), out var userId));
        Assert.Equal("Yousef Ahmed", user.GetProperty("name").GetString());
        Assert.Equal("yousef@example.com", user.GetProperty("email").GetString());
        Assert.Equal("+201012345678", user.GetProperty("phone").GetString());
        Assert.True(user.TryGetProperty("avatar_url", out var avatarUrl));
        Assert.Equal(JsonValueKind.Null, avatarUrl.ValueKind);
        Assert.False(user.GetProperty("is_verified").GetBoolean());
        Assert.EndsWith("Z", user.GetProperty("created_at").GetString());
        Assert.EndsWith("Z", user.GetProperty("updated_at").GetString());

        var tokens = root.GetProperty("tokens");
        var accessToken = tokens.GetProperty("access_token").GetString();
        var refreshToken = tokens.GetProperty("refresh_token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        Assert.False(string.IsNullOrWhiteSpace(refreshToken));
        Assert.Equal("Bearer", tokens.GetProperty("token_type").GetString());
        Assert.Equal(900, tokens.GetProperty("expires_in").GetInt32());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DorakDbContext>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var storedToken = await db.RefreshTokens.SingleAsync(rt => rt.UserId == userId);

        Assert.NotEqual(refreshToken, storedToken.TokenHash);
        Assert.Equal(tokenService.HashRefreshToken(refreshToken!), storedToken.TokenHash);
        Assert.Null(storedToken.RevokedAt);
    }

    [Fact]
    public async Task Register_WithIdentifierOnly_SupportsEmailOnlyAndPhoneOnlyUsers()
    {
        var emailOnlyResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Mona Hassan",
            identifier = "Mona@Example.com",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Created, emailOnlyResponse.StatusCode);

        using (var doc = await ReadJsonAsync(emailOnlyResponse))
        {
            var user = doc.RootElement.GetProperty("user");
            Assert.Equal("mona@example.com", user.GetProperty("email").GetString());
            Assert.Equal(JsonValueKind.Null, user.GetProperty("phone").ValueKind);
        }

        // A second email-only user (also null phone) must not trigger a unique index collision.
        var secondEmailOnlyResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Salma Khaled",
            identifier = "salma@example.com",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Created, secondEmailOnlyResponse.StatusCode);

        // Phone-only registration with local Egyptian format normalizes to +20...
        var phoneOnlyResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Omar Tarek",
            identifier = "01098765432",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Created, phoneOnlyResponse.StatusCode);

        using (var doc = await ReadJsonAsync(phoneOnlyResponse))
        {
            var user = doc.RootElement.GetProperty("user");
            Assert.Equal(JsonValueKind.Null, user.GetProperty("email").ValueKind);
            Assert.Equal("+201098765432", user.GetProperty("phone").GetString());
        }
    }

    [Fact]
    public async Task Register_WithDuplicateEmailOrPhone_Returns409ConflictWithErrorShape()
    {
        var initial = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Yousef Ahmed",
            identifier = "yousef@example.com",
            password = "StrongPassword1!",
            email = "yousef@example.com",
            phone = "+201012345678"
        });
        Assert.Equal(HttpStatusCode.Created, initial.StatusCode);

        var dupEmailResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Another User",
            identifier = "YOUSEF@EXAMPLE.COM",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupEmailResponse.StatusCode);

        using (var doc = await ReadJsonAsync(dupEmailResponse))
        {
            var root = doc.RootElement;
            Assert.Equal("USER_ALREADY_EXISTS", root.GetProperty("code").GetString());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
            Assert.True(root.GetProperty("errors").TryGetProperty("identifier", out var identifierErrors));
            Assert.NotEmpty(identifierErrors.EnumerateArray().ToArray());
        }

        // Duplicate phone using local Egyptian format (010... matches +2010...)
        var dupPhoneResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Another Phone User",
            identifier = "01012345678",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupPhoneResponse.StatusCode);
    }

    [Fact]
    public async Task Register_WithShortPasswordOrInvalidIdentifier_Returns400ValidationError()
    {
        var shortPasswordResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Yousef",
            identifier = "short@example.com",
            password = "1234567"
        });

        Assert.Equal(HttpStatusCode.BadRequest, shortPasswordResponse.StatusCode);
        using (var doc = await ReadJsonAsync(shortPasswordResponse))
        {
            var root = doc.RootElement;
            Assert.Equal("VALIDATION_ERROR", root.GetProperty("code").GetString());
            Assert.True(root.GetProperty("errors").TryGetProperty("password", out _));
        }

        var invalidIdentifierResponse = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Yousef",
            identifier = "not-an-email-or-phone",
            password = "StrongPassword1!"
        });

        Assert.Equal(HttpStatusCode.BadRequest, invalidIdentifierResponse.StatusCode);
        using (var doc = await ReadJsonAsync(invalidIdentifierResponse))
        {
            var root = doc.RootElement;
            Assert.Equal("VALIDATION_ERROR", root.GetProperty("code").GetString());
            Assert.True(root.GetProperty("errors").TryGetProperty("identifier", out _));
        }
    }

    [Fact]
    public async Task Login_WithEmailOrPhone_Returns200WithUserAndTokens()
    {
        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Karim Adel",
            identifier = "karim@example.com",
            password = "StrongPassword1!",
            email = "karim@example.com",
            phone = "+201122334455"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        // Login with email (case-insensitive)
        var emailLogin = await _client.PostAsJsonAsync("/auth/login", new
        {
            identifier = "KARIM@example.com",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.OK, emailLogin.StatusCode);

        using (var doc = await ReadJsonAsync(emailLogin))
        {
            Assert.Equal("karim@example.com", doc.RootElement.GetProperty("user").GetProperty("email").GetString());
            Assert.Equal("Bearer", doc.RootElement.GetProperty("tokens").GetProperty("token_type").GetString());
            Assert.Equal(900, doc.RootElement.GetProperty("tokens").GetProperty("expires_in").GetInt32());
        }

        // Login with E.164 phone
        var e164Login = await _client.PostAsJsonAsync("/auth/login", new
        {
            identifier = "+201122334455",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.OK, e164Login.StatusCode);

        // Login with Egyptian local phone format
        var localPhoneLogin = await _client.PostAsJsonAsync("/auth/login", new
        {
            identifier = "01122334455",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.OK, localPhoneLogin.StatusCode);
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_Returns401WithExpectedErrorContract()
    {
        await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Nadia Samir",
            identifier = "nadia@example.com",
            password = "StrongPassword1!"
        });

        var wrongPassword = await _client.PostAsJsonAsync("/auth/login", new
        {
            identifier = "nadia@example.com",
            password = "WrongPassword1!"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        using (var doc = await ReadJsonAsync(wrongPassword))
        {
            var root = doc.RootElement;
            Assert.Equal("Invalid credentials", root.GetProperty("message").GetString());
            Assert.Equal("INVALID_CREDENTIALS", root.GetProperty("code").GetString());
            Assert.False(root.TryGetProperty("errors", out _));
        }

        var unknownUser = await _client.PostAsJsonAsync("/auth/login", new
        {
            identifier = "missing@example.com",
            password = "StrongPassword1!"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        using (var doc = await ReadJsonAsync(unknownUser))
        {
            var root = doc.RootElement;
            Assert.Equal("Invalid credentials", root.GetProperty("message").GetString());
            Assert.Equal("INVALID_CREDENTIALS", root.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Refresh_RotatesTokensAndRevokesOldToken()
    {
        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Hossam Ali",
            identifier = "hossam@example.com",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        string initialRefreshToken;
        using (var doc = await ReadJsonAsync(register))
        {
            initialRefreshToken = doc.RootElement.GetProperty("tokens").GetProperty("refresh_token").GetString()!;
        }

        // First refresh succeeds and rotates token
        var refreshResponse = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refresh_token = initialRefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        string rotatedAccessToken;
        string rotatedRefreshToken;
        using (var doc = await ReadJsonAsync(refreshResponse))
        {
            Assert.False(doc.RootElement.TryGetProperty("user", out _));
            var tokens = doc.RootElement.GetProperty("tokens");
            rotatedAccessToken = tokens.GetProperty("access_token").GetString()!;
            rotatedRefreshToken = tokens.GetProperty("refresh_token").GetString()!;
            Assert.Equal("Bearer", tokens.GetProperty("token_type").GetString());
            Assert.Equal(900, tokens.GetProperty("expires_in").GetInt32());
        }

        Assert.NotEqual(initialRefreshToken, rotatedRefreshToken);

        // Reusing the revoked refresh token fails with 401
        var reusedOldResponse = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refresh_token = initialRefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, reusedOldResponse.StatusCode);
        using (var doc = await ReadJsonAsync(reusedOldResponse))
        {
            Assert.Equal("REFRESH_TOKEN_REVOKED", doc.RootElement.GetProperty("code").GetString());
        }

        // The new access token works on GET /auth/profile
        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/profile");
        profileRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", rotatedAccessToken);
        var profileResponse = await _client.SendAsync(profileRequest);
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);

        // The newly rotated refresh token can be used for a subsequent refresh
        var secondRefresh = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refresh_token = rotatedRefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, secondRefresh.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithUnknownOrExpiredToken_Returns401()
    {
        var unknownResponse = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refresh_token = "completely-unknown-refresh-token"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unknownResponse.StatusCode);

        // Register a user and manually expire their stored refresh token
        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Expired Token User",
            identifier = "expired@example.com",
            password = "StrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        string refreshToken;
        using (var doc = await ReadJsonAsync(register))
        {
            refreshToken = doc.RootElement.GetProperty("tokens").GetProperty("refresh_token").GetString()!;
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DorakDbContext>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            var hash = tokenService.HashRefreshToken(refreshToken);
            var entity = await db.RefreshTokens.SingleAsync(rt => rt.TokenHash == hash);
            entity.ExpiresAt = DateTime.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        }

        var expiredResponse = await _client.PostAsJsonAsync("/auth/refresh", new
        {
            refresh_token = refreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, expiredResponse.StatusCode);
        using (var doc = await ReadJsonAsync(expiredResponse))
        {
            Assert.Equal("REFRESH_TOKEN_EXPIRED", doc.RootElement.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Profile_WithValidBearerToken_ReturnsUser_AndRejectsMissingInvalidOrExpiredTokens()
    {
        // Missing token -> 401
        var unauthenticated = await _client.GetAsync("/auth/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using (var doc = await ReadJsonAsync(unauthenticated))
        {
            Assert.Equal("UNAUTHORIZED", doc.RootElement.GetProperty("code").GetString());
        }

        // Invalid token -> 401
        using (var invalidRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/profile"))
        {
            invalidRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.valid.jwt");
            var invalidResponse = await _client.SendAsync(invalidRequest);
            Assert.Equal(HttpStatusCode.Unauthorized, invalidResponse.StatusCode);
        }

        // Register and call /auth/profile with valid token -> 200
        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            name = "Laila Mansour",
            identifier = "laila@example.com",
            password = "StrongPassword1!",
            phone = "+201234567890"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        string userId;
        string accessToken;
        using (var doc = await ReadJsonAsync(register))
        {
            userId = doc.RootElement.GetProperty("user").GetProperty("id").GetString()!;
            accessToken = doc.RootElement.GetProperty("tokens").GetProperty("access_token").GetString()!;
        }

        using (var validRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/profile"))
        {
            validRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var validResponse = await _client.SendAsync(validRequest);
            Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);

            using var doc = await ReadJsonAsync(validResponse);
            var user = doc.RootElement.GetProperty("user");
            Assert.Equal(userId, user.GetProperty("id").GetString());
            Assert.Equal("Laila Mansour", user.GetProperty("name").GetString());
            Assert.Equal("laila@example.com", user.GetProperty("email").GetString());
            Assert.Equal("+201234567890", user.GetProperty("phone").GetString());
        }

        // Expired access token -> 401 with TOKEN_EXPIRED
        var expiredJwt = CreateExpiredJwt(userId);
        using (var expiredRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/profile"))
        {
            expiredRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", expiredJwt);
            var expiredResponse = await _client.SendAsync(expiredRequest);
            Assert.Equal(HttpStatusCode.Unauthorized, expiredResponse.StatusCode);

            using var doc = await ReadJsonAsync(expiredResponse);
            Assert.Equal("TOKEN_EXPIRED", doc.RootElement.GetProperty("code").GetString());
        }
    }

    private static string CreateExpiredJwt(string userId)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(DorakApiFactory.TestJwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: DorakApiFactory.TestJwtIssuer,
            audience: DorakApiFactory.TestJwtAudience,
            claims: [new Claim(JwtRegisteredClaimNames.Sub, userId)],
            notBefore: DateTime.UtcNow.AddMinutes(-10),
            expires: DateTime.UtcNow.AddMinutes(-5),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.False(string.IsNullOrWhiteSpace(body), $"Expected JSON response body for status {(int)response.StatusCode}");
        return JsonDocument.Parse(body);
    }
}
