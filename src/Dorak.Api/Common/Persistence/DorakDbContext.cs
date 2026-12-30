using Dorak.Api.Features.Auth.Entities;
using Microsoft.EntityFrameworkCore;

namespace Dorak.Api.Common.Persistence;

public sealed class DorakDbContext : DbContext
{
    public DorakDbContext(DbContextOptions<DorakDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DorakDbContext).Assembly);
    }
}
