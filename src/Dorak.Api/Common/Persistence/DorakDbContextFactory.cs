using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dorak.Api.Common.Persistence;

public sealed class DorakDbContextFactory : IDesignTimeDbContextFactory<DorakDbContext>
{
    public DorakDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = "Host=localhost;Port=5432;Database=dorak_dev;Username=postgres;Password=CHANGE_ME";
        }

        var optionsBuilder = new DbContextOptionsBuilder<DorakDbContext>();
        optionsBuilder.UseNpgsql(connectionString);

        return new DorakDbContext(optionsBuilder.Options);
    }
}
