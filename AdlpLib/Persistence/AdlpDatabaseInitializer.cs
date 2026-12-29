using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>
/// Initializes the ADL MySQL database and populates its reference data.
/// </summary>
public static class AdlpDatabaseInitializer
{
    private const string MySqlProvider = "Microting.EntityFrameworkCore.MySql";
    private const int MySqlMigrationLockTimeoutSeconds = 60;

    private static readonly SemaphoreSlim MigrationLock = new(1, 1);

    /// <summary>
    /// Applies pending MySQL migrations and populates reference data.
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
            if(!string.Equals(provider, MySqlProvider, StringComparison.Ordinal))
            {
                throw new NotSupportedException(
                    $"Database provider '{provider ?? "<null>"}' is not supported. ADL uses MySQL only.");
            }

            // Keep one connection open so the advisory lock applies to the complete migration run.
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

                await ApplyMySqlSchemaAsync(db, cancellationToken).ConfigureAwait(false);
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
        }
        finally
        {
            MigrationLock.Release();
        }
    }

    private static async Task ApplyMySqlSchemaAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(
            "SET SESSION default_storage_engine = InnoDB;",
            cancellationToken).ConfigureAwait(false);

        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task PopulateDataAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken)
    {
        await TaypeDeviceCatalogSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
        await DeviceParameterCatalogSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
        await MacAddressRangeSeeder.SeedAsync(db, cancellationToken).ConfigureAwait(false);
    }

    private static string CreateMySqlMigrationLockName(string databaseName)
    {
        var normalizedDatabaseName = string.IsNullOrWhiteSpace(databaseName)
            ? "default"
            : databaseName.Trim().ToLowerInvariant();

        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(normalizedDatabaseName)))[..32];

        return $"ADL:Migrate:{hash}";
    }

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
