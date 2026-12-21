using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>
/// Initializes the ADL database. MySQL is the primary provider and uses EF Core migrations.
/// SQLite is retained for local development and creates a fresh schema with EnsureCreated.
/// </summary>
public static class AdlpDatabaseInitializer
{
    private const string MySqlProvider = "Microting.EntityFrameworkCore.MySql";
    private const string SqliteProvider = "Microsoft.EntityFrameworkCore.Sqlite";

    private static readonly SemaphoreSlim MigrationLock = new(1, 1);

    /// <summary>
    /// Applies the MySQL migration set or creates a fresh SQLite development database.
    /// </summary>
    public static async Task ApplyPendingMigrationsAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        await MigrationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var provider = db.Database.ProviderName;

            if(string.Equals(provider, MySqlProvider, StringComparison.Ordinal))
            {
                // Keep one connection open so the session setting applies to all DDL commands.
                await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "SET SESSION default_storage_engine = InnoDB;",
                        cancellationToken).ConfigureAwait(false);

                    await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    await db.Database.CloseConnectionAsync().ConfigureAwait(false);
                }

                return;
            }

            if(string.Equals(provider, SqliteProvider, StringComparison.Ordinal))
            {
                // SQLite is a development fallback. Its schema is created from the current model;
                // the migration assembly is intentionally baselined for MySQL only.
                await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

                // EnsureCreated не изменяет уже существующую SQLite-схему.
                // Поэтому таблицу справочника создаём отдельным идемпотентным DDL.
                await db.Database.ExecuteSqlRawAsync(
                    @"CREATE TABLE IF NOT EXISTS DeviceParameters (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        ParameterIndex INTEGER NOT NULL,
                        DeviceType TEXT NOT NULL,
                        DeviceCode TEXT NOT NULL,
                        DataType TEXT NOT NULL,
                        JsonName TEXT NOT NULL,
                        Name TEXT NOT NULL,
                        Description TEXT NOT NULL
                    );",
                    cancellationToken).ConfigureAwait(false);

                await db.Database.ExecuteSqlRawAsync(
                    @"CREATE UNIQUE INDEX IF NOT EXISTS IX_DeviceParameters_DeviceCode_Index
                      ON DeviceParameters (DeviceCode, ParameterIndex);",
                    cancellationToken).ConfigureAwait(false);
                return;
            }

            throw new NotSupportedException(
                $"Database provider '{provider ?? "<null>"}' is not supported.");
        }
        finally
        {
            MigrationLock.Release();
        }
    }
}
