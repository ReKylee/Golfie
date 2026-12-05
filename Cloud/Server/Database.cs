using System;
using Golfie.Economy;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Golfie.Server;

internal static class Database
{
    internal static DbContextOptions<PurchaseDbContext> Options(string connectionString)
    {
        var connection = new NpgsqlConnectionStringBuilder(connectionString)
        {
            SslMode = SslMode.VerifyFull,
            GssEncryptionMode = GssEncryptionMode.Disable,
            IncludeErrorDetail = false,
            PersistSecurityInfo = false,
            LogParameters = false,
            Pooling = true,
            Timeout = 5,
            CommandTimeout = 15,
            SearchPath = "public",
            Options = "-c synchronous_commit=on"
        };
        connection.MaxPoolSize = Math.Min(connection.MaxPoolSize, 8);
        if (Uri.CheckHostName(connection.Host) == UriHostNameType.Unknown ||
            string.IsNullOrWhiteSpace(connection.Database) || string.IsNullOrWhiteSpace(connection.Username))
            throw new InvalidOperationException("GOLFIE_DATABASE requires a primary host, database and username.");

        // A claim must commit exactly once. Never replay an ambiguous command automatically.
        return new DbContextOptionsBuilder<PurchaseDbContext>()
            .UseNpgsql(connection.ConnectionString)
            .EnableSensitiveDataLogging(false)
            .Options;
    }
}
