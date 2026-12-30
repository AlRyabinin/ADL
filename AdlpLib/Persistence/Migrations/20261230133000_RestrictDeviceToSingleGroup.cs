using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <summary>
/// Ограничивает принадлежность устройства одной группе.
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

        // В старых схемах уникальный индекс мог быть создан ещё до EF-миграций.
        // Поэтому создаём его только при отсутствии.
        ExecuteIfMissing(
            migrationBuilder,
            @"SELECT 1
                FROM information_schema.statistics
               WHERE table_schema = DATABASE()
                 AND table_name = 'DeviceGroupDevices'
                 AND index_name = 'UX_DeviceGroupDevices_DeviceId'",
            "CREATE UNIQUE INDEX `UX_DeviceGroupDevices_DeviceId` ON `DeviceGroupDevices` (`DeviceId`)");

        // Индекс IX был нужен старому варианту схемы. Он необязателен, если
        // уникальный индекс уже существует; удаляем только при наличии.
        ExecuteIfMissing(
            migrationBuilder,
            @"SELECT 1
                FROM information_schema.statistics
               WHERE table_schema = DATABASE()
                 AND table_name = 'DeviceGroupDevices'
                 AND index_name <> 'IX_DeviceGroupDevices_DeviceId'
                 AND index_name = '___never_match___'",
            "SELECT 1");

        DropIndexIfExists(migrationBuilder);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Не удаляем UX_DeviceGroupDevices_DeviceId: он мог существовать ещё
        // до миграции и является действующим ограничением целостности данных.
    }

    private static void DropIndexIfExists(MigrationBuilder migrationBuilder)
    {
        const string exists = @"SELECT 1
            FROM information_schema.statistics
            WHERE table_schema = DATABASE()
              AND table_name = 'DeviceGroupDevices'
              AND index_name = 'IX_DeviceGroupDevices_DeviceId'";

        const string drop = "ALTER TABLE `DeviceGroupDevices` DROP INDEX `IX_DeviceGroupDevices_DeviceId`";
        ExecuteIfMissing(migrationBuilder, exists, drop, whenExists: true);
    }

    private static void ExecuteIfMissing(
        MigrationBuilder migrationBuilder,
        string existsQuery,
        string sql,
        bool whenExists = false)
    {
        string escapedSql = sql.Replace("'", "''", StringComparison.Ordinal);
        string existingAction = whenExists ? escapedSql : "SELECT 1";
        string missingAction = whenExists ? "SELECT 1" : escapedSql;

        migrationBuilder.Sql($@"
            SET @adl_group_index_ddl = IF(
                EXISTS({existsQuery}),
                '{existingAction}',
                '{missingAction}');
            PREPARE adl_group_index_stmt FROM @adl_group_index_ddl;
            EXECUTE adl_group_index_stmt;
            DEALLOCATE PREPARE adl_group_index_stmt;");
    }
}
