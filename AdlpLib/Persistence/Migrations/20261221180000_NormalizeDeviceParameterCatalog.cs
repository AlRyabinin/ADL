using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <inheritdoc />
public partial class NormalizeDeviceParameterCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("RENAME TABLE `DeviceParameters` TO `DeviceParameters_Legacy`;");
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
            CONSTRAINT `FK_DeviceTypeParameters_DeviceParameters_ParameterId`
                FOREIGN KEY (`ParameterId`) REFERENCES `DeviceParameters` (`Id`) ON DELETE CASCADE,
            CONSTRAINT `FK_DeviceTypeParameters_DeviceParameterDescriptions_DescriptionKey`
                FOREIGN KEY (`DescriptionKey`) REFERENCES `DeviceParameterDescriptions` (`Key`) ON DELETE RESTRICT
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

        migrationBuilder.Sql(@"INSERT INTO `DeviceParameterDescriptions` (`Key`,`Description`)
            SELECT DISTINCT LOWER(SHA2(`Description`,256)),`Description` FROM `DeviceParameters_Legacy`;");
        migrationBuilder.Sql(@"INSERT INTO `DeviceParameters`
            (`ParameterIndex`,`ObjectType`,`DataType`,`JsonName`,`Name`)
            SELECT `ParameterIndex`,`ObjectType`,`DataType`,`JsonName`,
                   COALESCE(MAX(NULLIF(`Name`,`JsonName`)),MAX(`Name`))
            FROM `DeviceParameters_Legacy`
            GROUP BY `ParameterIndex`,`ObjectType`,`DataType`,`JsonName`;");
        migrationBuilder.Sql(@"INSERT INTO `DeviceTypeParameters`
            (`DeviceType`,`ParameterId`,`DescriptionKey`,`CanGet`,`CanSet`)
            SELECT legacy.`DeviceType`,parameter.`Id`,
                   LOWER(SHA2(legacy.`Description`,256)),legacy.`CanGet`,legacy.`CanSet`
            FROM `DeviceParameters_Legacy` AS legacy
            INNER JOIN `DeviceParameters` AS parameter
                ON parameter.`ParameterIndex`=legacy.`ParameterIndex`
                AND parameter.`ObjectType`=legacy.`ObjectType`
                AND parameter.`DataType`=legacy.`DataType`
                AND parameter.`JsonName`=legacy.`JsonName`;");
        migrationBuilder.DropTable(name: "DeviceParameters_Legacy");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"CREATE TABLE `DeviceParameters_Legacy` (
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
        migrationBuilder.Sql(@"INSERT INTO `DeviceParameters_Legacy`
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
        migrationBuilder.RenameTable(name: "DeviceParameters_Legacy", newName: "DeviceParameters");
    }
}
