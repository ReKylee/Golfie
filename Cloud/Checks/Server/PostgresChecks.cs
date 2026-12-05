using System;
using System.Threading.Tasks;
using Golfie.Economy;
using Golfie.Server;
using Microsoft.EntityFrameworkCore;
using Npgsql;

internal static class PostgresChecks
{
    public static async Task RunAsync(string economyJson, string coursesJson, string retiredJson)
    {
        var server = Database.Options("Host=127.0.0.1;Database=golfie_test;Username=test;SSL Mode=Disable");
        await using (var db = new PurchaseDbContext(server))
        {
            var enforced = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
            if (enforced.SslMode != SslMode.VerifyFull || enforced.GssEncryptionMode != GssEncryptionMode.Disable)
                throw new Exception("Server connections must verify the TLS certificate and hostname.");
        }

        string connection = Environment.GetEnvironmentVariable("GOLFIE_TEST_DATABASE");
        if (connection == null)
        {
            Console.WriteLine("Skipping PostgreSQL integration checks. GOLFIE_TEST_DATABASE is unset.");
            return;
        }

        var test = new NpgsqlConnectionStringBuilder(connection);
        if (test.Database != "golfie_test")
            throw new InvalidOperationException("Use an empty disposable database named golfie_test.");

        // Plaintext is allowed only in this test assembly for a disposable loopback server.
        var options = test.Host == "127.0.0.1" && test.SslMode == SslMode.Disable
            ? new DbContextOptionsBuilder<PurchaseDbContext>().UseNpgsql(connection).Options
            : Database.Options(connection);

        await using (var db = new PurchaseDbContext(options))
        {
            long tables = await db.Database.SqlQueryRaw<long>("""
                SELECT count(*) AS "Value" FROM pg_catalog.pg_tables
                WHERE schemaname NOT IN ('pg_catalog', 'information_schema')
                """).SingleAsync();
            if (tables != 0)
                throw new InvalidOperationException("The PostgreSQL test database already contains tables.");

            await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
        }

        await LedgerChecks.RunAsync(options);
        await ReleaseChecks.RunAsync(options, economyJson, coursesJson, retiredJson);
        Console.WriteLine("PostgreSQL integration checks passed.");
    }
}
