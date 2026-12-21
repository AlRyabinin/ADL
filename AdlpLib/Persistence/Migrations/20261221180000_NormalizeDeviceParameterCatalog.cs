using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <inheritdoc />
public partial class NormalizeDeviceParameterCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Сохраняем исходные данные во временной таблице текущего соединения.
        // Постоянные таблицы с суффиксами Legacy не создаются.
        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `_DeviceParametersSource`;");
        // При повторном запуске после старой частично выполненной версии миграции
        // исходные данные могли остаться в DeviceParameters_Legacy. Берём их,
        // если такая таблица существует; иначе используем исходную DeviceParameters.
        migrationBuilder.Sql(@"SET @adl_parameter_source =
            IF(EXISTS(
                SELECT 1 FROM information_schema.tables
                WHERE table_schema = DATABASE()
                  AND table_name = 'DeviceParameters_Legacy'),
                'DeviceParameters_Legacy',
                IF(EXISTS(
                    SELECT 1 FROM information_schema.tables
                    WHERE table_schema = DATABASE()
                      AND table_name = 'DeviceParameters_Legace'),
                    'DeviceParameters_Legace',
                    'DeviceParameters'));
            SET @adl_parameter_sql = CONCAT(
                'CREATE TEMPORARY TABLE `_DeviceParametersSource` AS SELECT * FROM `',
                @adl_parameter_source, '`');
            PREPARE adl_parameter_stmt FROM @adl_parameter_sql;
            EXECUTE adl_parameter_stmt;
            DEALLOCATE PREPARE adl_parameter_stmt;");

        // Удаляем остатки неудачного предыдущего запуска в правильном порядке.
        migrationBuilder.Sql("DROP TABLE IF EXISTS `DeviceTypeParameters`;");
        migrationBuilder.Sql("DROP TABLE IF EXISTS `DeviceParameters`;");
        migrationBuilder.Sql("DROP TABLE IF EXISTS `DeviceParameterDescriptions`;");

        migrationBuilder.Sql(@"CREATE TABLE `DeviceParameters` (
            `Id` BIGINT NOT NULL AUTO_INCREMENT,
            `ParameterIndex` INT NOT NULL,
            `ObjectType` VARCHAR(32) NOT NULL DEFAULT 'DEVICE',
            `DataType` VARCHAR(32) NOT NULL,
            `JsonName` VARCHAR(128) NOT NULL,
            `Name` VARCHAR(255) NOT NULL,
            PRIMARY KEY (`Id`),
            UNIQUE KEY `IX_DeviceParameters_ObjectType_Index` (`ObjectType`,`ParameterIndex`)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

        migrationBuilder.Sql(@"CREATE TABLE `DeviceParameterDescriptions` (
            `Key` VARCHAR(64) NOT NULL,
            `Description` TEXT NOT NULL,
            PRIMARY KEY (`Key`)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

        migrationBuilder.Sql(@"CREATE TABLE `DeviceTypeParameters` (
            `DeviceType` VARCHAR(100) NOT NULL,
            `ParameterId` BIGINT NOT NULL,
            `DescriptionKey` VARCHAR(64) NOT NULL,
            `CanGet` TINYINT(1) NULL,
            `CanSet` TINYINT(1) NULL,
            PRIMARY KEY (`DeviceType`,`ParameterId`),
            KEY `IX_DeviceTypeParameters_ParameterId` (`ParameterId`),
            KEY `IX_DeviceTypeParameters_DescriptionKey` (`DescriptionKey`),
            CONSTRAINT `FK_DTP_DP_ParameterId`
                FOREIGN KEY (`ParameterId`) REFERENCES `DeviceParameters` (`Id`) ON DELETE CASCADE,
            CONSTRAINT `FK_DTP_DPD_DescKey`
                FOREIGN KEY (`DescriptionKey`) REFERENCES `DeviceParameterDescriptions` (`Key`) ON DELETE RESTRICT
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

        migrationBuilder.Sql(@"INSERT INTO `DeviceParameterDescriptions` (`Key`,`Description`)
            SELECT DISTINCT LOWER(SHA2(`Description`,256)),`Description`
            FROM `_DeviceParametersSource`;");

        migrationBuilder.Sql(@"INSERT INTO `DeviceParameters`
            (`ParameterIndex`,`ObjectType`,`DataType`,`JsonName`,`Name`)
            SELECT `ParameterIndex`,`ObjectType`,`DataType`,`JsonName`,
                   COALESCE(MAX(NULLIF(`Name`,`JsonName`)),MAX(`Name`))
            FROM `_DeviceParametersSource`
            GROUP BY `ParameterIndex`,`ObjectType`,`DataType`,`JsonName`;");

        migrationBuilder.Sql(@"INSERT INTO `DeviceTypeParameters`
            (`DeviceType`,`ParameterId`,`DescriptionKey`,`CanGet`,`CanSet`)
            SELECT source.`DeviceType`,parameter.`Id`,
                   LOWER(SHA2(source.`Description`,256)),source.`CanGet`,source.`CanSet`
            FROM `_DeviceParametersSource` AS source
            INNER JOIN `DeviceParameters` AS parameter
                ON parameter.`ParameterIndex`=source.`ParameterIndex`
                AND parameter.`ObjectType`=source.`ObjectType`
                AND parameter.`DataType`=source.`DataType`
                AND parameter.`JsonName`=source.`JsonName`;");

        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `_DeviceParametersSource`;");
        // Удаляем таблицу, оставшуюся от прежнего неудачного запуска.
        migrationBuilder.Sql("DROP TABLE IF EXISTS `DeviceParameters_Legacy`;");
        migrationBuilder.Sql("DROP TABLE IF EXISTS `DeviceParameters_Legace`;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Собираем исходную структуру во временную таблицу, затем восстанавливаем
        // DeviceParameters без создания постоянных Legacy-таблиц.
        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `_DeviceParametersRollback`;");
        migrationBuilder.Sql(@"CREATE TEMPORARY TABLE `_DeviceParametersRollback` (
            `ParameterIndex` INT NOT NULL,
            `DeviceType` VARCHAR(100) NOT NULL,
            `DeviceCode` VARCHAR(50) NOT NULL,
            `ObjectType` VARCHAR(32) NOT NULL DEFAULT 'DEVICE',
            `CanGet` TINYINT(1) NULL,
            `CanSet` TINYINT(1) NULL,
            `DataType` VARCHAR(32) NOT NULL,
            `JsonName` VARCHAR(128) NOT NULL,
            `Name` VARCHAR(255) NOT NULL,
            `Description` TEXT NOT NULL
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

        migrationBuilder.Sql(@"INSERT INTO `_DeviceParametersRollback`
            (`ParameterIndex`,`DeviceType`,`DeviceCode`,`ObjectType`,`CanGet`,`CanSet`,
             `DataType`,`JsonName`,`Name`,`Description`)
            SELECT parameter.`ParameterIndex`,typeParameter.`DeviceType`,
                   UPPER(typeParameter.`DeviceType`),parameter.`ObjectType`,
                   typeParameter.`CanGet`,typeParameter.`CanSet`,
                   parameter.`DataType`,parameter.`JsonName`,parameter.`Name`,description.`Description`
            FROM `DeviceTypeParameters` AS typeParameter
            INNER JOIN `DeviceParameters` AS parameter ON parameter.`Id`=typeParameter.`ParameterId`
            INNER JOIN `DeviceParameterDescriptions` AS description ON description.`Key`=typeParameter.`DescriptionKey`;");

        migrationBuilder.DropTable(name: "DeviceTypeParameters");
        migrationBuilder.DropTable(name: "DeviceParameters");
        migrationBuilder.DropTable(name: "DeviceParameterDescriptions");

        migrationBuilder.Sql(@"CREATE TABLE `DeviceParameters` (
            `Id` BIGINT NOT NULL AUTO_INCREMENT,
            `ParameterIndex` INT NOT NULL,
            `DeviceType` VARCHAR(100) NOT NULL,
            `DeviceCode` VARCHAR(50) NOT NULL,
            `ObjectType` VARCHAR(32) NOT NULL DEFAULT 'DEVICE',
            `CanGet` TINYINT(1) NULL,
            `CanSet` TINYINT(1) NULL,
            `DataType` VARCHAR(32) NOT NULL,
            `JsonName` VARCHAR(128) NOT NULL,
            `Name` VARCHAR(255) NOT NULL,
            `Description` TEXT NOT NULL,
            PRIMARY KEY (`Id`),
            UNIQUE KEY `IX_DeviceParameters_DeviceCode_ObjectType_Index`
                (`DeviceCode`,`ObjectType`,`ParameterIndex`)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

        migrationBuilder.Sql(@"INSERT INTO `DeviceParameters`
            (`ParameterIndex`,`DeviceType`,`DeviceCode`,`ObjectType`,`CanGet`,`CanSet`,
             `DataType`,`JsonName`,`Name`,`Description`)
            SELECT `ParameterIndex`,`DeviceType`,`DeviceCode`,`ObjectType`,`CanGet`,`CanSet`,
                   `DataType`,`JsonName`,`Name`,`Description`
            FROM `_DeviceParametersRollback`;");

        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `_DeviceParametersRollback`;");
    }
}
