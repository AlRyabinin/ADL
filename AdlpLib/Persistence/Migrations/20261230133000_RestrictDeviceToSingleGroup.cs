using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <summary>
/// Ограничивает принадлежность устройства одной группой.
/// При наличии дублей сохраняет связь с группой с наименьшим Id.
/// </summary>
[DbContext(typeof(AdlpDbContext))]
[Migration("20261230133000_RestrictDeviceToSingleGroup")]
public sealed class RestrictDeviceToSingleGroup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            DELETE extraLink
              FROM DeviceGroupDevices AS extraLink
              INNER JOIN DeviceGroupDevices AS keeper
                ON keeper.DeviceId = extraLink.DeviceId
               AND keeper.GroupId < extraLink.GroupId;");

        // В старых БД уникальный индекс мог существовать до EF-миграций.
        EnsureIndex(
            migrationBuilder,
            "UX_DeviceGroupDevices_DeviceId",
            "CREATE UNIQUE INDEX `UX_DeviceGroupDevices_DeviceId` ON `DeviceGroupDevices` (`DeviceId`)");

        // Удаляем только именованный вспомогательный индекс, если он присутствует.
        DropIndexIfExists(migrationBuilder, "IX_DeviceGroupDevices_DeviceId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Не удаляем уникальный индекс: он мог существовать ещё до миграции.
        // Снятие ограничения могло бы разрешить повторное добавление устройств в группы.
    }

    private static void EnsureIndex(
        MigrationBuilder migrationBuilder,
        string indexName,
        string createSql)
    {
        string exists = $@"SELECT 1
            FROM information_schema.statistics
            WHERE table_schema = DATABASE()
              AND table_name = 'DeviceGroupDevices'
              AND index_name = '{indexName}'";

        ExecuteConditionalDdl(migrationBuilder, exists, createSql, executeWhenExists: false);
    }

    private static void DropIndexIfExists(
        MigrationBuilder migrationBuilder,
        string indexName)
    {
        string exists = $@"SELECT 1
            FROM information_schema.statistics
            WHERE table_schema = DATABASE()
              AND table_name = 'DeviceGroupDevices'
              AND index_name = '{indexName}'";

        string dropSql = $"ALTER TABLE `DeviceGroupDevices` DROP INDEX `{indexName}`";
        ExecuteConditionalDdl(migrationBuilder, exists, dropSql, executeWhenExists: true);
    }

    private static void ExecuteConditionalDdl(
        MigrationBuilder migrationBuilder,
        string existsQuery,
        string sql,
        bool executeWhenExists)
    {
        string escapedSql = sql.Replace("'", "''", StringComparison.Ordinal);
        string whenExists = executeWhenExists ? escapedSql : "SELECT 1";
        string whenMissing = executeWhenExists ? "SELECT 1" : escapedSql;

        migrationBuilder.Sql($@"
            SET @adl_group_index_ddl = IF(
                EXISTS({existsQuery}),
                '{whenExists}',
                '{whenMissing}');
            PREPARE adl_group_index_stmt FROM @adl_group_index_ddl;
            EXECUTE adl_group_index_stmt;
            DEALLOCATE PREPARE adl_group_index_stmt;");
    }
}
