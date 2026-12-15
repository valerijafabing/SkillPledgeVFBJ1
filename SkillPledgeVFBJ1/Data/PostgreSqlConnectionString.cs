using Microsoft.Extensions.Configuration;
using Npgsql;

namespace SkillPledgeVFBJ1.Data;

public static class PostgreSqlConnectionString
{
    public static string FromConfiguration(IConfiguration configuration)
    {
        var connectionString = configuration["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = configuration.GetConnectionString("DefaultConnection");
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Configure DATABASE_URL or ConnectionStrings:DefaultConnection for PostgreSQL.");
        }

        return Normalize(connectionString);
    }

    public static string Normalize(string connectionString)
    {
        if (!Uri.TryCreate(connectionString, UriKind.Absolute, out var uri))
        {
            return new NpgsqlConnectionStringBuilder(connectionString).ConnectionString;
        }

        if (!uri.Scheme.Equals("postgres", StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals("postgresql", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "PostgreSQL connection URLs must use the postgres:// or postgresql:// scheme.");
        }

        var separator = uri.UserInfo.IndexOf(':');
        if (separator <= 0 || separator == uri.UserInfo.Length - 1)
        {
            throw new InvalidOperationException(
                "The PostgreSQL connection URL must include a username and password.");
        }

        var database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        if (string.IsNullOrWhiteSpace(database))
        {
            throw new InvalidOperationException(
                "The PostgreSQL connection URL must include a database name.");
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port < 0 ? 5432 : uri.Port,
            Database = database,
            Username = Uri.UnescapeDataString(uri.UserInfo[..separator]),
            Password = Uri.UnescapeDataString(uri.UserInfo[(separator + 1)..]),
            SslMode = SslMode.VerifyFull,
            ChannelBinding = ChannelBinding.Require
        };

        foreach (var parameter in uri.Query.TrimStart('?')
                     .Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var valueSeparator = parameter.IndexOf('=');
            var key = DecodeQueryComponent(
                valueSeparator < 0 ? parameter : parameter[..valueSeparator]);
            var value = DecodeQueryComponent(
                valueSeparator < 0 ? string.Empty : parameter[(valueSeparator + 1)..]);

            switch (key.ToLowerInvariant())
            {
                case "sslmode" when value.Equals("require", StringComparison.OrdinalIgnoreCase) ||
                                     value.Equals("verify-full", StringComparison.OrdinalIgnoreCase):
                    break;
                case "channel_binding" when value.Equals("require", StringComparison.OrdinalIgnoreCase):
                    break;
                case "sslmode":
                case "channel_binding":
                    throw new InvalidOperationException(
                        $"The PostgreSQL URL parameter '{key}' weakens or conflicts with the required Neon TLS settings.");
                default:
                    throw new InvalidOperationException(
                        $"The PostgreSQL URL parameter '{key}' is not supported. Use an Npgsql connection string in ConnectionStrings:DefaultConnection for additional options.");
            }
        }

        return builder.ConnectionString;
    }

    private static string DecodeQueryComponent(string value) =>
        Uri.UnescapeDataString(value.Replace('+', ' '));
}
