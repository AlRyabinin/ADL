using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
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
    private const int MySqlMigrationLockTimeoutSeconds = 60;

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
                // Keep one connection open so both the session setting and advisory lock
                // apply to every DDL command in this migration run.
                var connection = db.Database.GetDbConnection();
                await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

                bool migrationLockAcquired = false;
                string migrationLockName = CreateMySqlMigrationLockName(connection.Database);

                try
                {
                    migrationLockAcquired = await AcquireMySqlMigrationLockAsync(
                        connection,
                        migrationLockName,
                        cancellationToken).ConfigureAwait(false);

                    if(!migrationLockAcquired)
                    {
                        throw new TimeoutException(
                            $"Не удалось получить блокировку миграции MySQL за {MySqlMigrationLockTimeoutSeconds} секунд.");
                    }

                    await db.Database.ExecuteSqlRawAsync(
                        "SET SESSION default_storage_engine = InnoDB;",
                        cancellationToken).ConfigureAwait(false);

                    await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);

                    // The catalog seed runs under the same server-wide lock as migrations.
                    await DeviceParameterCatalogSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    try
                    {
                        if(migrationLockAcquired)
                        {
                            await ReleaseMySqlMigrationLockAsync(
                                connection,
                                migrationLockName,
                                CancellationToken.None).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        await db.Database.CloseConnectionAsync().ConfigureAwait(false);
                    }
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
                        ObjectType TEXT NOT NULL DEFAULT 'DEVICE',
                        CanGet INTEGER NULL,
                        CanSet INTEGER NULL,
                        DataType TEXT NOT NULL,
                        JsonName TEXT NOT NULL,
                        Name TEXT NOT NULL,
                        Description TEXT NOT NULL
                    );",
                    cancellationToken).ConfigureAwait(false);

                await EnsureSqliteObjectTypeColumnAsync(db, cancellationToken).ConfigureAwait(false);
                await EnsureSqliteAccessFlagColumnsAsync(db, cancellationToken).ConfigureAwait(false);

                await db.Database.ExecuteSqlRawAsync(
                    "DROP INDEX IF EXISTS IX_DeviceParameters_DeviceCode_Index;",
                    cancellationToken).ConfigureAwait(false);

                await db.Database.ExecuteSqlRawAsync(
                    @"CREATE UNIQUE INDEX IF NOT EXISTS IX_DeviceParameters_DeviceCode_ObjectType_Index
                      ON DeviceParameters (DeviceCode, ObjectType, ParameterIndex);",
                    cancellationToken).ConfigureAwait(false);

                await DeviceParameterCatalogSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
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

    /// <summary>
    /// Adds the ObjectType column to an existing SQLite catalog without recreating the database.
    /// </summary>
    private static async Task EnsureSqliteObjectTypeColumnAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var connection = db.Database.GetDbConnection();
            bool hasObjectType = false;

            await using(var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info('DeviceParameters');";
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while(await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    if(string.Equals(reader.GetString(1), "ObjectType", StringComparison.OrdinalIgnoreCase))
                    {
                        hasObjectType = true;
                        break;
                    }
                }
            }

            if(!hasObjectType)
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE DeviceParameters ADD COLUMN ObjectType TEXT NOT NULL DEFAULT 'DEVICE';",
                    cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Adds nullable GET/SET columns to an existing SQLite parameter catalog.
    /// </summary>
    private static async Task EnsureSqliteAccessFlagColumnsAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var connection = db.Database.GetDbConnection();
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            await using(var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info('DeviceParameters');";
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while(await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    columns.Add(reader.GetString(1));
            }

            if(!columns.Contains("CanGet"))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE DeviceParameters ADD COLUMN CanGet INTEGER NULL;",
                    cancellationToken).ConfigureAwait(false);
            }

            if(!columns.Contains("CanSet"))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE DeviceParameters ADD COLUMN CanSet INTEGER NULL;",
                    cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Creates a MySQL advisory-lock name unique to the target database and no longer than 64 characters.
    /// </summary>
    private static string CreateMySqlMigrationLockName(string databaseName)
    {
        var normalizedDatabaseName = string.IsNullOrWhiteSpace(databaseName)
            ? "default"
            : databaseName.Trim().ToLowerInvariant();

        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(normalizedDatabaseName)))[..32];

        return $"ADL:Migrate:{hash}";
    }

    /// <summary>
    /// Acquires a server-wide MySQL advisory lock so separate ADL processes cannot migrate the same database concurrently.
    /// </summary>
    private static async Task<bool> AcquireMySqlMigrationLockAsync(
        DbConnection connection,
        string lockName,
        CancellationToken cancellationToken)
    {
        var result = await ExecuteMySqlScalarAsync(
            connection,
            "SELECT GET_LOCK(@lockName, @timeoutSeconds);",
            lockName,
            MySqlMigrationLockTimeoutSeconds,
            cancellationToken).ConfigureAwait(false);

        return result is not null &&
               result != DBNull.Value &&
               Convert.ToInt32(result) == 1;
    }

    /// <summary>
    /// Releases the MySQL advisory lock held by the current connection.
    /// </summary>
    private static async Task ReleaseMySqlMigrationLockAsync(
        DbConnection connection,
        string lockName,
        CancellationToken cancellationToken)
    {
        await ExecuteMySqlScalarAsync(
            connection,
            "SELECT RELEASE_LOCK(@lockName);",
            lockName,
            null,
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<object?> ExecuteMySqlScalarAsync(
        DbConnection connection,
        string sql,
        string lockName,
        int? timeoutSeconds,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var lockParameter = command.CreateParameter();
        lockParameter.ParameterName = "@lockName";
        lockParameter.Value = lockName;
        command.Parameters.Add(lockParameter);

        if(timeoutSeconds.HasValue)
        {
            var timeoutParameter = command.CreateParameter();
            timeoutParameter.ParameterName = "@timeoutSeconds";
            timeoutParameter.Value = timeoutSeconds.Value;
            command.Parameters.Add(timeoutParameter);
        }

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }
}
