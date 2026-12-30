using Dorak.Api.Common.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Dorak.Api.Tests.Infrastructure;

public sealed class DorakApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestJwtSecret = "dorak-test-jwt-secret-key-with-at-least-32-bytes!!";
    public const string TestJwtIssuer = "dorak-api-test";
    public const string TestJwtAudience = "dorak-client-test";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=dorak_test");
        builder.UseSetting("Jwt:Issuer", TestJwtIssuer);
        builder.UseSetting("Jwt:Audience", TestJwtAudience);
        builder.UseSetting("Jwt:SecretKey", TestJwtSecret);
        builder.UseSetting("Jwt:AccessTokenExpirationSeconds", "900");
        builder.UseSetting("Jwt:RefreshTokenExpirationDays", "30");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<DorakDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<DorakDbContext>>();
            services.RemoveAll<DorakDbContext>();

            services.AddDbContext<DorakDbContext>(options =>
                options.UseSqlite(_connection));
        });
    }

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DorakDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
