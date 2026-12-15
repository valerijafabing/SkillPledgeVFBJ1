using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace SkillPledgeVFBJ1.Data;

public sealed class PostgreSqlApplicationDbContextFactory
    : IDesignTimeDbContextFactory<PostgreSqlApplicationDbContext>
{
    public PostgreSqlApplicationDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("DATABASE_URL_UNPOOLED")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set DATABASE_URL_UNPOOLED (a direct, non-pooled PostgreSQL URL) or ConnectionStrings__DefaultConnection before running PostgreSQL EF migrations.");
        }

        var npgsqlConnectionString = new NpgsqlConnectionStringBuilder(
            PostgreSqlConnectionString.Normalize(connectionString));
        var host = npgsqlConnectionString.Host;
        if (!string.IsNullOrEmpty(host) &&
            host.Contains("-pooler", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "PostgreSQL schema migrations require a direct, non-pooled connection. Set DATABASE_URL_UNPOOLED or a direct ConnectionStrings__DefaultConnection.");
        }

        var options = new DbContextOptionsBuilder<PostgreSqlApplicationDbContext>()
            .UseNpgsql(
                npgsqlConnectionString.ConnectionString,
                postgres => postgres.MigrationsAssembly(
                    typeof(PostgreSqlApplicationDbContext).Assembly.GetName().Name))
            .Options;

        return new PostgreSqlApplicationDbContext(options);
    }
}
