using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SkillPledgeVFBJ1.Data;

public static class WorkPulseDatabaseServiceCollectionExtensions
{
    public static IServiceCollection AddWorkPulseDatabase(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var provider = configuration["Database:Provider"] ?? "SqlServer";
        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Configure ConnectionStrings:DefaultConnection for SQL Server.");
            }

            services.AddDbContext<ApplicationDbContext>(
                options => options.UseSqlServer(connectionString));
            return services;
        }

        if (provider.Equals("PostgreSql", StringComparison.OrdinalIgnoreCase) ||
            provider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
        {
            var connectionString = PostgreSqlConnectionString.FromConfiguration(configuration);
            services.AddDbContext<PostgreSqlApplicationDbContext>(
                options => options.UseNpgsql(
                    connectionString,
                    postgres => postgres.MigrationsAssembly(
                        typeof(PostgreSqlApplicationDbContext).Assembly.GetName().Name)));
            services.AddScoped<ApplicationDbContext>(
                serviceProvider =>
                    serviceProvider.GetRequiredService<PostgreSqlApplicationDbContext>());
            return services;
        }

        throw new InvalidOperationException(
            $"Unsupported database provider '{provider}'. Use 'SqlServer' or 'PostgreSql'.");
    }
}
