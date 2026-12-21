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
                await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
                await EnsureSqliteDeviceParameterCatalogAsync(db, cancellationToken).ConfigureAwait(false);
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

    /// <summary>Создаёт нормализованные таблицы SQLite и переносит данные прежнего каталога.</summary>
    private static async Task EnsureSqliteDeviceParameterCatalogAsync(AdlpDbContext db, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var connection = db.Database.GetDbConnection();
            if(await SqliteTableExistsAsync(connection, "DeviceParameters", ct).ConfigureAwait(false))
            {
                var columns = await GetSqliteColumnsAsync(connection, "DeviceParameters", ct).ConfigureAwait(false);
                if(columns.Contains("DeviceType"))
                {
                    var rows = await ReadLegacyDeviceParametersAsync(connection, columns, ct).ConfigureAwait(false);
                    await ExecuteSqliteAsync(connection, "ALTER TABLE DeviceParameters RENAME TO DeviceParameters_Legacy;", ct).ConfigureAwait(false);
                    await ExecuteSqliteAsync(connection, "DROP INDEX IF EXISTS IX_DeviceParameters_DeviceCode_ObjectType_Index;", ct).ConfigureAwait(false);
                    await CreateSqliteDeviceParameterTablesAsync(connection, ct).ConfigureAwait(false);
                    await CopyLegacyDeviceParametersAsync(connection, rows, ct).ConfigureAwait(false);
                    await ExecuteSqliteAsync(connection, "DROP TABLE DeviceParameters_Legacy;", ct).ConfigureAwait(false);
                }
            }
            await CreateSqliteDeviceParameterTablesAsync(connection, ct).ConfigureAwait(false);
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static async Task CreateSqliteDeviceParameterTablesAsync(DbConnection connection, CancellationToken ct)
    {
        await ExecuteSqliteAsync(connection, @"CREATE TABLE IF NOT EXISTS DeviceParameters (
            Id INTEGER PRIMARY KEY AUTOINCREMENT, ParameterIndex INTEGER NOT NULL,
            ObjectType TEXT NOT NULL DEFAULT 'DEVICE', DataType TEXT NOT NULL,
            JsonName TEXT NOT NULL, Name TEXT NOT NULL
        );", ct).ConfigureAwait(false);
        await ExecuteSqliteAsync(connection,
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_DeviceParameters_ObjectType_Index ON DeviceParameters (ObjectType, ParameterIndex);", ct).ConfigureAwait(false);
        await ExecuteSqliteAsync(connection, @"CREATE TABLE IF NOT EXISTS DeviceParameterDescriptions (
            `Key` TEXT NOT NULL PRIMARY KEY, Description TEXT NOT NULL
        );", ct).ConfigureAwait(false);
        await ExecuteSqliteAsync(connection, @"CREATE TABLE IF NOT EXISTS DeviceTypeParameters (
            DeviceType TEXT NOT NULL, ParameterId INTEGER NOT NULL, DescriptionKey TEXT NOT NULL,
            CanGet INTEGER NULL, CanSet INTEGER NULL, PRIMARY KEY (DeviceType, ParameterId),
            FOREIGN KEY (ParameterId) REFERENCES DeviceParameters(Id) ON DELETE CASCADE,
            FOREIGN KEY (DescriptionKey) REFERENCES DeviceParameterDescriptions(`Key`) ON DELETE RESTRICT
        );", ct).ConfigureAwait(false);
        await ExecuteSqliteAsync(connection,
            "CREATE INDEX IF NOT EXISTS IX_DeviceTypeParameters_ParameterId ON DeviceTypeParameters (ParameterId);", ct).ConfigureAwait(false);
        await ExecuteSqliteAsync(connection,
            "CREATE INDEX IF NOT EXISTS IX_DeviceTypeParameters_DescriptionKey ON DeviceTypeParameters (DescriptionKey);", ct).ConfigureAwait(false);
    }

    private static async Task<bool> SqliteTableExistsAsync(DbConnection connection, string table, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name=@name LIMIT 1;";
        AddSqliteParameter(command, "@name", table);
        return await command.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    private static async Task<HashSet<string>> GetSqliteColumnsAsync(DbConnection connection, string table, CancellationToken ct)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{table.Replace("'", "''")}');";
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while(await reader.ReadAsync(ct).ConfigureAwait(false))
            columns.Add(reader.GetString(1));
        return columns;
    }

    private static async Task<List<LegacyDeviceParameterRow>> ReadLegacyDeviceParametersAsync(
        DbConnection connection, HashSet<string> columns, CancellationToken ct)
    {
        string objectType = columns.Contains("ObjectType") ? "ObjectType" : "'DEVICE'";
        string canGet = columns.Contains("CanGet") ? "CanGet" : "NULL";
        string canSet = columns.Contains("CanSet") ? "CanSet" : "NULL";
        await using var command = connection.CreateCommand();
        command.CommandText = $@"SELECT ParameterIndex, DeviceType, {objectType}, {canGet}, {canSet},
            DataType, JsonName, Name, Description FROM DeviceParameters;";
        var rows = new List<LegacyDeviceParameterRow>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while(await reader.ReadAsync(ct).ConfigureAwait(false))
            rows.Add(new LegacyDeviceParameterRow
            {
                Index = Convert.ToInt32(reader.GetValue(0)),
                DeviceType = Convert.ToString(reader.GetValue(1)) ?? string.Empty,
                ObjectType = Convert.ToString(reader.GetValue(2)) ?? "DEVICE",
                CanGet = reader.IsDBNull(3) ? null : Convert.ToBoolean(reader.GetValue(3)),
                CanSet = reader.IsDBNull(4) ? null : Convert.ToBoolean(reader.GetValue(4)),
                DataType = Convert.ToString(reader.GetValue(5)) ?? string.Empty,
                JsonName = Convert.ToString(reader.GetValue(6)) ?? string.Empty,
                Name = Convert.ToString(reader.GetValue(7)) ?? string.Empty,
                Description = reader.IsDBNull(8) ? string.Empty : Convert.ToString(reader.GetValue(8)) ?? string.Empty
            });
        return rows;
    }

    private static async Task CopyLegacyDeviceParametersAsync(
        DbConnection connection, IReadOnlyCollection<LegacyDeviceParameterRow> rows, CancellationToken ct)
    {
        var ids = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach(var group in rows.GroupBy(x => $"{x.ObjectType.Trim().ToUpperInvariant()}\u001f{x.Index}", StringComparer.OrdinalIgnoreCase))
        {
            var sample = group.First();
            var name = group.Where(x => !string.Equals(x.Name, x.JsonName, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Name).FirstOrDefault() ?? sample.Name;
            await using(var insert = connection.CreateCommand())
            {
                insert.CommandText = @"INSERT OR IGNORE INTO DeviceParameters
                    (ParameterIndex,ObjectType,DataType,JsonName,Name) VALUES (@i,@o,@d,@j,@n);";
                AddSqliteParameter(insert, "@i", sample.Index);
                AddSqliteParameter(insert, "@o", sample.ObjectType);
                AddSqliteParameter(insert, "@d", sample.DataType);
                AddSqliteParameter(insert, "@j", sample.JsonName);
                AddSqliteParameter(insert, "@n", name);
                await insert.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            await using(var query = connection.CreateCommand())
            {
                query.CommandText = "SELECT Id FROM DeviceParameters WHERE ObjectType=@o AND ParameterIndex=@i;";
                AddSqliteParameter(query, "@o", sample.ObjectType);
                AddSqliteParameter(query, "@i", sample.Index);
                ids[group.Key] = Convert.ToInt64(await query.ExecuteScalarAsync(ct).ConfigureAwait(false));
            }
        }

        foreach(var row in rows)
        {
            string key = CreateDescriptionKey(row.Description);
            await using(var description = connection.CreateCommand())
            {
                description.CommandText = @"INSERT OR IGNORE INTO DeviceParameterDescriptions (`Key`,Description)
                    VALUES (@key,@description);";
                AddSqliteParameter(description, "@key", key);
                AddSqliteParameter(description, "@description", row.Description);
                await description.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            string parameterKey = $"{row.ObjectType.Trim().ToUpperInvariant()}\u001f{row.Index}";
            await using(var link = connection.CreateCommand())
            {
                link.CommandText = @"INSERT OR REPLACE INTO DeviceTypeParameters
                    (DeviceType,ParameterId,DescriptionKey,CanGet,CanSet)
                    VALUES (@type,@parameter,@description,@get,@set);";
                AddSqliteParameter(link, "@type", row.DeviceType);
                AddSqliteParameter(link, "@parameter", ids[parameterKey]);
                AddSqliteParameter(link, "@description", key);
                AddSqliteParameter(link, "@get", row.CanGet.HasValue ? (object)(row.CanGet.Value ? 1 : 0) : DBNull.Value);
                AddSqliteParameter(link, "@set", row.CanSet.HasValue ? (object)(row.CanSet.Value ? 1 : 0) : DBNull.Value);
                await link.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }
    }

    private static string CreateDescriptionKey(string description) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(description))).ToLowerInvariant();

    private static void AddSqliteParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static async Task ExecuteSqliteAsync(DbConnection connection, string sql, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private sealed class LegacyDeviceParameterRow
    {
        public int Index { get; set; }
        public string DeviceType { get; set; } = string.Empty;
        public string ObjectType { get; set; } = "DEVICE";
        public bool? CanGet { get; set; }
        public bool? CanSet { get; set; }
        public string DataType { get; set; } = string.Empty;
        public string JsonName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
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
