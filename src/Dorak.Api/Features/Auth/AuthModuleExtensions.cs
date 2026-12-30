using System.Text;
using System.Text.Json;
using Dorak.Api.Common.Errors;
using Dorak.Api.Features.Auth.Configuration;
using Dorak.Api.Features.Auth.Entities;
using Dorak.Api.Features.Auth.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace Dorak.Api.Features.Auth;

public static class AuthModuleExtensions
{
    public static IServiceCollection AddAuthModule(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var jwtSection = configuration.GetSection(JwtOptions.SectionName);
        var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();

        if (string.IsNullOrWhiteSpace(jwtOptions.SecretKey) || Encoding.UTF8.GetByteCount(jwtOptions.SecretKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SecretKey must be configured and at least 32 bytes long. " +
                "Configure it via environment variables (Jwt__SecretKey), dotnet user-secrets, or appsettings.Development.json.");
        }

        if (!environment.IsDevelopment() &&
            !environment.IsEnvironment("Testing") &&
            jwtOptions.SecretKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Placeholder Jwt:SecretKey cannot be used outside Development/Testing environments.");
        }

        services.Configure<JwtOptions>(jwtSection);
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IAuthService, AuthService>();

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey));

        services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };

                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();

                        if (context.Response.HasStarted)
                        {
                            return;
                        }

                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        context.Response.ContentType = "application/json; charset=utf-8";

                        var isExpired = context.AuthenticateFailure is SecurityTokenExpiredException;
                        var error = new ApiErrorResponse(
                            Message: isExpired
                                ? "Access token has expired."
                                : "Authentication is required.",
                            Code: isExpired ? "TOKEN_EXPIRED" : "UNAUTHORIZED");

                        await JsonSerializer.SerializeAsync(
                            context.Response.Body,
                            error,
                            ApiJsonOptions.Default,
                            context.HttpContext.RequestAborted);
                    },
                    OnForbidden = async context =>
                    {
                        if (context.Response.HasStarted)
                        {
                            return;
                        }

                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        context.Response.ContentType = "application/json; charset=utf-8";

                        var error = new ApiErrorResponse(
                            Message: "You do not have permission to perform this action.",
                            Code: "FORBIDDEN");

                        await JsonSerializer.SerializeAsync(
                            context.Response.Body,
                            error,
                            ApiJsonOptions.Default,
                            context.HttpContext.RequestAborted);
                    }
                };
            });

        services.AddAuthorization();

        return services;
    }
}
