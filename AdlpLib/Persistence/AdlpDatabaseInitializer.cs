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

                    // Phase 1: apply every pending schema migration.
                    await ApplyMySqlSchemaAsync(db, cancellationToken).ConfigureAwait(false);

                    // Phase 2: populate reference data only after the complete schema exists.
                    await PopulateDataAsync(db, cancellationToken).ConfigureAwait(false);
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
                // Phase 1: create/update the complete SQLite development schema.
                await ApplySqliteSchemaAsync(db, cancellationToken).ConfigureAwait(false);

                // Phase 2: populate reference data after schema creation is complete.
                await PopulateDataAsync(db, cancellationToken).ConfigureAwait(false);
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


    /// <summary>Этап 1 для MySQL: применяет только миграции структуры базы данных.</summary>
    private static async Task ApplyMySqlSchemaAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(
            "SET SESSION default_storage_engine = InnoDB;",
            cancellationToken).ConfigureAwait(false);

        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Этап 1 для SQLite: создаёт структуру и обновляет её совместимость со старыми версиями.</summary>
    private static async Task ApplySqliteSchemaAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
        await EnsureSqliteDeviceParameterCatalogAsync(db, cancellationToken).ConfigureAwait(false);
        await EnsureSqliteMacAddressRangesTableAsync(db, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Этап 2: после завершения всех миграций заполняет справочники.</summary>
    private static async Task PopulateDataAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken)
    {
        // IDs are part of the SID/UUID identity algorithm, so device types are seeded first.
        await TaypeDeviceCatalogSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
        await DeviceParameterCatalogSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
        await MacAddressRangeSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Создаёт таблицу диапазонов MAC в существующей SQLite-БД без пересоздания остальных таблиц.</summary>
    private static async Task EnsureSqliteMacAddressRangesTableAsync(
        AdlpDbContext db,
        CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS MacAddressRanges (
                Id INTEGER NOT NULL CONSTRAINT PK_MacAddressRanges PRIMARY KEY AUTOINCREMENT,
                Name varchar(100) NOT NULL,
                AssignmentType varchar(16) NOT NULL,
                Prefix varchar(17) NOT NULL,
                StartAddress INTEGER NOT NULL,
                EndAddress INTEGER NOT NULL,
                IsEnabled INTEGER NOT NULL DEFAULT 1,
                Description varchar(255) NOT NULL DEFAULT ''
            );
            CREATE INDEX IF NOT EXISTS IX_MacAddressRanges_IsEnabled
                ON MacAddressRanges (IsEnabled);", ct).ConfigureAwait(false);
    }

    /// <summary>Переводит старый каталог параметров SQLite на двухтабличную схему.</summary>
    private static async Task EnsureSqliteDeviceParameterCatalogAsync(
        AdlpDbContext db,
        CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var connection = db.Database.GetDbConnection();

            if(!await SqliteTableExistsAsync(connection, "DeviceParameters", ct).ConfigureAwait(false))
                return;

            bool hasTypeLinks = await SqliteTableExistsAsync(connection, "DeviceTypeParameters", ct)
                .ConfigureAwait(false);

            var rows = new List<SqliteCatalogMigrationRow>();

            if(hasTypeLinks)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = @"
                    SELECT p.Id, p.ParameterIndex, p.ObjectType, p.DataType, p.JsonName, p.Name,
                           t.DeviceType, t.CanGet, t.CanSet, COALESCE(d.Description, '')
                    FROM DeviceParameters AS p
                    LEFT JOIN DeviceTypeParameters AS t ON t.ParameterId = p.Id
                    LEFT JOIN DeviceParameterDescriptions AS d ON d.`Key` = t.DescriptionKey
                    ORDER BY p.Id, t.DeviceType;";
                await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while(await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    rows.Add(new SqliteCatalogMigrationRow
                    {
                        Id = Convert.ToInt64(reader.GetValue(0)),
                        Index = Convert.ToInt32(reader.GetValue(1)),
                        ObjectType = Convert.ToString(reader.GetValue(2)) ?? "DEVICE",
                        DataType = Convert.ToString(reader.GetValue(3)) ?? string.Empty,
                        JsonName = Convert.ToString(reader.GetValue(4)) ?? string.Empty,
                        Name = Convert.ToString(reader.GetValue(5)) ?? string.Empty,
                        DeviceType = reader.IsDBNull(6) ? string.Empty : Convert.ToString(reader.GetValue(6)) ?? string.Empty,
                        CanGet = reader.IsDBNull(7) ? null : Convert.ToBoolean(reader.GetValue(7)),
                        CanSet = reader.IsDBNull(8) ? null : Convert.ToBoolean(reader.GetValue(8)),
                        Description = Convert.ToString(reader.GetValue(9)) ?? string.Empty
                    });
                }
            }
            else
            {
                // Support the earlier flat SQLite catalog (one row per device type).
                var columns = await GetSqliteColumnsAsync(connection, "DeviceParameters", ct)
                    .ConfigureAwait(false);
                if(!columns.Contains("DeviceType"))
                    return;

                string objectType = columns.Contains("ObjectType") ? "ObjectType" : "'DEVICE'";
                string canGet = columns.Contains("CanGet") ? "CanGet" : "NULL";
                string canSet = columns.Contains("CanSet") ? "CanSet" : "NULL";
                string description = columns.Contains("Description") ? "COALESCE(Description, '')" : "''";

                await using var command = connection.CreateCommand();
                command.CommandText = $@"SELECT Id, ParameterIndex, {objectType}, DataType, JsonName,
                    Name, DeviceType, {canGet}, {canSet}, {description}
                    FROM DeviceParameters ORDER BY ParameterIndex, DeviceType;";
                await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while(await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    rows.Add(new SqliteCatalogMigrationRow
                    {
                        Id = Convert.ToInt64(reader.GetValue(0)),
                        Index = Convert.ToInt32(reader.GetValue(1)),
                        ObjectType = Convert.ToString(reader.GetValue(2)) ?? "DEVICE",
                        DataType = Convert.ToString(reader.GetValue(3)) ?? string.Empty,
                        JsonName = Convert.ToString(reader.GetValue(4)) ?? string.Empty,
                        Name = Convert.ToString(reader.GetValue(5)) ?? string.Empty,
                        DeviceType = Convert.ToString(reader.GetValue(6)) ?? string.Empty,
                        CanGet = reader.IsDBNull(7) ? null : Convert.ToBoolean(reader.GetValue(7)),
                        CanSet = reader.IsDBNull(8) ? null : Convert.ToBoolean(reader.GetValue(8)),
                        Description = Convert.ToString(reader.GetValue(9)) ?? string.Empty
                    });
                }
            }

            if(hasTypeLinks)
                await ExecuteSqliteAsync(connection, "DROP TABLE DeviceTypeParameters;", ct).ConfigureAwait(false);

            await ExecuteSqliteAsync(connection,
                "DROP INDEX IF EXISTS IX_DeviceParameters_ObjectType_Index;", ct).ConfigureAwait(false);
            await ExecuteSqliteAsync(connection,
                "DROP INDEX IF EXISTS IX_DeviceParameters_DeviceCode_ObjectType_Index;", ct).ConfigureAwait(false);
            await ExecuteSqliteAsync(connection,
                "ALTER TABLE DeviceParameters RENAME TO DeviceParameters_Legacy;", ct).ConfigureAwait(false);

            await ExecuteSqliteAsync(connection, "DROP TABLE IF EXISTS DeviceParameters_New;", ct).ConfigureAwait(false);

            await ExecuteSqliteAsync(connection, "DROP TABLE IF EXISTS DeviceParameterDescriptions_New;", ct).ConfigureAwait(false);
            await ExecuteSqliteAsync(connection, @"CREATE TABLE DeviceParameterDescriptions_New (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Description TEXT NOT NULL,
                Language TEXT NOT NULL DEFAULT 'РУ'
            );", ct).ConfigureAwait(false);

            await ExecuteSqliteAsync(connection, @"CREATE TABLE DeviceParameters_New (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ParameterIndex INTEGER NOT NULL,
                ObjectType TEXT NOT NULL DEFAULT 'DEVICE',
                DataType TEXT NOT NULL,
                JsonName TEXT NOT NULL,
                Name TEXT NOT NULL,
                ValueRange TEXT NOT NULL DEFAULT '',
                DescriptionId INTEGER NOT NULL,
                CanGet INTEGER NULL,
                CanSet INTEGER NULL,
                IsPresent_dc96 INTEGER NOT NULL DEFAULT 0,
                IsPresent_dim220 INTEGER NOT NULL DEFAULT 0,
                IsPresent_ikb INTEGER NOT NULL DEFAULT 0,
                IsPresent_pixelgate INTEGER NOT NULL DEFAULT 0,
                IsPresent_mobigate INTEGER NOT NULL DEFAULT 0,
                IsPresent_netgate INTEGER NOT NULL DEFAULT 0,
                IsPresent_netgate8 INTEGER NOT NULL DEFAULT 0,
                IsPresent_pictgate INTEGER NOT NULL DEFAULT 0,
                IsPresent_pu24 INTEGER NOT NULL DEFAULT 0,
                IsPresent_pu6 INTEGER NOT NULL DEFAULT 0,
                FOREIGN KEY (DescriptionId) REFERENCES DeviceParameterDescriptions_New(Id) ON DELETE RESTRICT
            );", ct).ConfigureAwait(false);

            foreach(var group in rows.GroupBy(
                x => $"{x.ObjectType.Trim().ToUpperInvariant()}\u001f{x.Index}",
                StringComparer.OrdinalIgnoreCase))
            {
                var sample = group.First();
                string descriptionText = ComposeSqliteDescription(group);
                int descriptionId;
                await using(var descriptionCommand = connection.CreateCommand())
                {
                    descriptionCommand.CommandText = @"INSERT INTO DeviceParameterDescriptions_New (Description, Language)
                        SELECT @description, 'РУ'
                        WHERE NOT EXISTS (SELECT 1 FROM DeviceParameterDescriptions_New WHERE Description = @description AND Language = 'РУ');";
                    AddSqliteParameter(descriptionCommand, "@description", descriptionText);
                    await descriptionCommand.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                await using(var idCommand = connection.CreateCommand())
                {
                    idCommand.CommandText = "SELECT Id FROM DeviceParameterDescriptions_New WHERE Description = @description LIMIT 1;";
                    AddSqliteParameter(idCommand, "@description", descriptionText);
                    descriptionId = Convert.ToInt32(await idCommand.ExecuteScalarAsync(ct).ConfigureAwait(false));
                }

                await using(var insert = connection.CreateCommand())
                {
                    insert.CommandText = @"INSERT INTO DeviceParameters_New
                        (Id, ParameterIndex, ObjectType, DataType, JsonName, Name, ValueRange,
                         DescriptionId, CanGet, CanSet,
                         IsPresent_dc96, IsPresent_dim220, IsPresent_ikb, IsPresent_pixelgate, IsPresent_mobigate,
                         IsPresent_netgate, IsPresent_netgate8, IsPresent_pictgate, IsPresent_pu24, IsPresent_pu6)
                        VALUES
                        (@id, @index, @objectType, @dataType, @jsonName, @name, '',
                         @descriptionId, @canGet, @canSet,
                         @dc96, @dim220, @ikb, @pixelgate, @mobigate,
                         @netgate, @netgate8, @pictgate, @pu24, @pu6);";

                    AddSqliteParameter(insert, "@id", sample.Id);
                    AddSqliteParameter(insert, "@index", sample.Index);
                    AddSqliteParameter(insert, "@objectType", sample.ObjectType);
                    AddSqliteParameter(insert, "@dataType", sample.DataType);
                    AddSqliteParameter(insert, "@jsonName", sample.JsonName);
                    AddSqliteParameter(insert, "@name", SelectSqliteDisplayName(group));
                    AddSqliteParameter(insert, "@descriptionId", descriptionId);
                    AddSqliteParameter(insert, "@canGet", MergeSqliteAccessFlag(group.Select(x => x.CanGet)) is bool canGet ? (object)(canGet ? 1 : 0) : DBNull.Value);
                    AddSqliteParameter(insert, "@canSet", MergeSqliteAccessFlag(group.Select(x => x.CanSet)) is bool canSet ? (object)(canSet ? 1 : 0) : DBNull.Value);
                    AddSqliteParameter(insert, "@dc96", IsPresent(group, "dc96") ? 1 : 0);
                    AddSqliteParameter(insert, "@dim220", IsPresent(group, "dim220") ? 1 : 0);
                    AddSqliteParameter(insert, "@ikb", IsPresent(group, "ikb") ? 1 : 0);
                    AddSqliteParameter(insert, "@pixelgate", IsPresent(group, "pixelgate") ? 1 : 0);
                    AddSqliteParameter(insert, "@mobigate", IsPresent(group, "mobigate") ? 1 : 0);
                    AddSqliteParameter(insert, "@netgate", IsPresent(group, "netgate") ? 1 : 0);
                    AddSqliteParameter(insert, "@netgate8", IsPresent(group, "netgate8") ? 1 : 0);
                    AddSqliteParameter(insert, "@pictgate", IsPresent(group, "pictgate") ? 1 : 0);
                    AddSqliteParameter(insert, "@pu24", IsPresent(group, "pu24") ? 1 : 0);
                    AddSqliteParameter(insert, "@pu6", IsPresent(group, "pu6") ? 1 : 0);
                    await insert.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
            }

            await ExecuteSqliteAsync(connection, "DROP TABLE DeviceParameters_Legacy;", ct).ConfigureAwait(false);
            await ExecuteSqliteAsync(connection, "DROP TABLE IF EXISTS DeviceParameterDescriptions;", ct).ConfigureAwait(false);
            await ExecuteSqliteAsync(connection, "ALTER TABLE DeviceParameterDescriptions_New RENAME TO DeviceParameterDescriptions;", ct).ConfigureAwait(false);
            await ExecuteSqliteAsync(connection, "ALTER TABLE DeviceParameters_New RENAME TO DeviceParameters;", ct).ConfigureAwait(false);
            await ExecuteSqliteAsync(connection,
                "CREATE UNIQUE INDEX IF NOT EXISTS IX_DeviceParameters_ObjectType_Index ON DeviceParameters (ObjectType, ParameterIndex);", ct)
                .ConfigureAwait(false);
            await ExecuteSqliteAsync(connection,
                "CREATE INDEX IF NOT EXISTS IX_DeviceParameters_DescriptionId ON DeviceParameters (DescriptionId);", ct)
                .ConfigureAwait(false);
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static bool IsPresent(IEnumerable<SqliteCatalogMigrationRow> rows, string deviceType) =>
        rows.Any(x => string.Equals(x.DeviceType, deviceType, StringComparison.OrdinalIgnoreCase));

    private static bool? MergeSqliteAccessFlag(IEnumerable<bool?> values)
    {
        var flags = values.ToList();
        if(flags.Any(x => x == false))
            return false;
        if(flags.Any(x => x == true))
            return true;
        return null;
    }

    private static string SelectSqliteDisplayName(IEnumerable<SqliteCatalogMigrationRow> rows)
    {
        var values = rows
            .Where(x => !string.Equals(x.Name, x.JsonName, StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(x => x.Count())
            .Select(x => x.Key);
        return values.FirstOrDefault() ?? rows.First().Name;
    }

    private static string ComposeSqliteDescription(IEnumerable<SqliteCatalogMigrationRow> rows)
    {
        var descriptions = rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Description))
            .GroupBy(x => x.Description.Trim(), StringComparer.Ordinal)
            .Select(group => new
            {
                Text = group.Key,
                Types = group.Select(x => x.DeviceType).Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            })
            .ToList();

        if(descriptions.Count == 0)
            return string.Empty;
        if(descriptions.Count == 1)
            return descriptions[0].Text;

        return string.Join(
            Environment.NewLine + Environment.NewLine,
            descriptions.Select(x => $"{string.Join(", ", x.Types)}: {x.Text}"));
    }

    private sealed class SqliteCatalogMigrationRow
    {
        public long Id { get; set; }
        public int Index { get; set; }
        public string ObjectType { get; set; } = "DEVICE";
        public string DataType { get; set; } = string.Empty;
        public string JsonName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public bool? CanGet { get; set; }
        public bool? CanSet { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    private static async Task<bool> SqliteTableExistsAsync(DbConnection connection, string table, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name=@name LIMIT 1;";
        AddSqliteParameter(command, "@name", table);
        return await command.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    private static async Task<HashSet<string>> GetSqliteColumnsAsync(
        DbConnection connection,
        string table,
        CancellationToken ct)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{table.Replace("'", "''")}');";
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while(await reader.ReadAsync(ct).ConfigureAwait(false))
            columns.Add(reader.GetString(1));
        return columns;
    }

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
