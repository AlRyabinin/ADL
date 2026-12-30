using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <summary>
/// Создаёт справочник кодов типов устройств и гарантирует наличие кодов,
/// используемых базовым каталогом ADL.
/// </summary>
[DbContext(typeof(AdlpDbContext))]
[Migration("20261230150000_EnsureDeviceUnitCodes")]
public sealed class EnsureDeviceUnitCodes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // В старой схеме taypeDevices.typeCodeUnit ссылается на этот справочник.
        // Создание повторно-безопасное: существующая таблица и её строки сохраняются.
        migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `taypeCodeUnit` (
            `typeCodeUnit` CHAR(2) NOT NULL,
            `Name` VARCHAR(32) NOT NULL,
            `comment` VARCHAR(255) NULL,
            `idtxtDCon` INT NULL,
            `regWebUser` VARCHAR(50) NOT NULL,
            `DateRec` DATETIME NULL,
            `DateRecOn` TIMESTAMP NOT NULL
                DEFAULT CURRENT_TIMESTAMP
                ON UPDATE CURRENT_TIMESTAMP,
            PRIMARY KEY (`typeCodeUnit`),
            KEY `IDX_taypeCodeUnit_idtxtDCon` (`idtxtDCon`)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

        // Эти два кода используются TaypeDeviceCatalogSeeder.
        // INSERT IGNORE добавляет только отсутствующие записи и не перезаписывает
        // существующие описания/наименования в справочнике.
        migrationBuilder.Sql(@"INSERT IGNORE INTO `taypeCodeUnit`
            (`typeCodeUnit`, `Name`, `regWebUser`)
            VALUES
                ('00', '00', 'ADL.Server'),
                ('02', '02', 'ADL.Server');");

        // На старой БД внешний ключ уже существует. На новых БД создаём его,
        // чтобы структура соответствовала прежней схеме конфигуратора.
        const string exists = @"SELECT 1
            FROM information_schema.TABLE_CONSTRAINTS
            WHERE CONSTRAINT_SCHEMA = DATABASE()
              AND TABLE_NAME = 'taypeDevices'
              AND CONSTRAINT_NAME = 'FK_taypeDevices_typeCodeUnit'
              AND CONSTRAINT_TYPE = 'FOREIGN KEY'";

        const string create = @"ALTER TABLE `taypeDevices`
            ADD CONSTRAINT `FK_taypeDevices_typeCodeUnit`
            FOREIGN KEY (`typeCodeUnit`)
            REFERENCES `taypeCodeUnit` (`typeCodeUnit`)
            ON DELETE NO ACTION";

        string escapedCreate = create.Replace("'", "''", StringComparison.Ordinal);
        migrationBuilder.Sql($@"
            SET @adl_type_code_fk_ddl = IF(
                EXISTS({exists}),
                'SELECT 1',
                '{escapedCreate}');
            PREPARE adl_type_code_fk_stmt FROM @adl_type_code_fk_ddl;
            EXECUTE adl_type_code_fk_stmt;
            DEALLOCATE PREPARE adl_type_code_fk_stmt;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Справочник используется taypeDevices и может содержать прежние значения.
        // Миграция не удаляет ни таблицу, ни коды при откате.
    }
}
