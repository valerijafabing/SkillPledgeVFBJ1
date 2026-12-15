using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkillPledgeVFBJ1.Data;
using Xunit;

namespace SkillPledgeVFBJ1.Tests;

public class PostgreSqlProviderRegressionTests
{
    [Fact]
    public void Neon_url_is_converted_to_secure_npgsql_connection_string()
    {
        var connectionString = PostgreSqlConnectionString.Normalize(
            "postgresql://workpulse:test%40pass@example.neon.tech/workpulse?sslmode=require&channel_binding=require");
        var parsed = new DbConnectionStringBuilder
        {
            ConnectionString = connectionString
        };

        Assert.Equal("example.neon.tech", parsed["Host"]);
        Assert.Equal("5432", Convert.ToString(parsed["Port"]));
        Assert.Equal("workpulse", parsed["Database"]);
        Assert.Equal("workpulse", parsed["Username"]);
        Assert.Equal("test@pass", parsed["Password"]);
        Assert.Equal("VerifyFull", parsed["SSL Mode"]);
        Assert.Equal("Require", parsed["Channel Binding"]);
    }

    [Fact]
    public void PostgreSql_configuration_registers_a_separate_migration_context()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSql",
                ["DATABASE_URL"] =
                    "postgresql://workpulse:not-used@example.neon.tech/workpulse?sslmode=require&channel_binding=require"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddWorkPulseDatabase(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        Assert.IsType<PostgreSqlApplicationDbContext>(context);
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        var migrations = context.Database.GetMigrations().ToArray();
        var migration = Assert.Single(migrations);
        Assert.EndsWith("_InitialPostgreSqlSchema", migration, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_seeding_fails_clearly_when_required_password_configuration_is_missing()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection()
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        using var provider = services.BuildServiceProvider();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DbSeeder.SeedConfiguredAccountsAsync(provider));

        Assert.Contains("DemoAccounts:ManagerPassword", error.Message, StringComparison.Ordinal);
    }
}
