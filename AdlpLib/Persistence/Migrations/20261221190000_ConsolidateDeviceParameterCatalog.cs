using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <inheritdoc />
public partial class ConsolidateDeviceParameterCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "ValueRange", table: "DeviceParameters", type: "varchar(512)", maxLength: 512, nullable: false, defaultValue: "");
        migrationBuilder.AddColumn<string>(name: "DescriptionKey", table: "DeviceParameters", type: "varchar(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<bool>(name: "CanGet", table: "DeviceParameters", type: "tinyint(1)", nullable: true);
        migrationBuilder.AddColumn<bool>(name: "CanSet", table: "DeviceParameters", type: "tinyint(1)", nullable: true);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_dc96", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_dim220", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_ikb", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_pixelgate", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_mobigate", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_netgate", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_netgate8", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_pictgate", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_pu24", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>(name: "IsPresent_pu6", table: "DeviceParameters", type: "tinyint(1)", nullable: false, defaultValue: false);

        migrationBuilder.Sql("SET SESSION group_concat_max_len = 4194304;");

        migrationBuilder.Sql(@"CREATE TEMPORARY TABLE `_DeviceParameterMergedDescriptions` AS
            SELECT typeParameter.`ParameterId`,
                   CASE WHEN COUNT(DISTINCT description.`Description`) <= 1
                        THEN MAX(description.`Description`)
                        ELSE GROUP_CONCAT(DISTINCT CONCAT(typeParameter.`DeviceType`, ': ', description.`Description`)
                             ORDER BY typeParameter.`DeviceType` SEPARATOR '\\n\\n')
                   END AS `Description`
            FROM `DeviceTypeParameters` AS typeParameter
            INNER JOIN `DeviceParameterDescriptions` AS description
                ON description.`Key` = typeParameter.`DescriptionKey`
            GROUP BY typeParameter.`ParameterId`;");

        migrationBuilder.Sql(@"INSERT IGNORE INTO `DeviceParameterDescriptions` (`Key`, `Description`)
            SELECT LOWER(SHA2(`Description`, 256)), `Description`
            FROM `_DeviceParameterMergedDescriptions` WHERE `Description` IS NOT NULL;");

        migrationBuilder.Sql(@"UPDATE `DeviceParameters` AS parameter
            INNER JOIN `_DeviceParameterMergedDescriptions` AS merged ON merged.`ParameterId` = parameter.`Id`
            SET parameter.`DescriptionKey` = LOWER(SHA2(merged.`Description`, 256));");

        migrationBuilder.Sql(@"INSERT IGNORE INTO `DeviceParameterDescriptions` (`Key`, `Description`)
            VALUES (LOWER(SHA2('', 256)), '');");
        migrationBuilder.Sql(@"UPDATE `DeviceParameters`
            SET `DescriptionKey` = LOWER(SHA2('', 256)) WHERE `DescriptionKey` IS NULL;");

        migrationBuilder.Sql(@"CREATE TEMPORARY TABLE `_DeviceParameterConsolidation` AS
            SELECT typeParameter.`ParameterId`,
                   CASE WHEN SUM(CASE WHEN typeParameter.`CanGet` = 0 THEN 1 ELSE 0 END) > 0 THEN 0
                        WHEN SUM(CASE WHEN typeParameter.`CanGet` = 1 THEN 1 ELSE 0 END) > 0 THEN 1 ELSE NULL END AS `CanGet`,
                   CASE WHEN SUM(CASE WHEN typeParameter.`CanSet` = 0 THEN 1 ELSE 0 END) > 0 THEN 0
                        WHEN SUM(CASE WHEN typeParameter.`CanSet` = 1 THEN 1 ELSE 0 END) > 0 THEN 1 ELSE NULL END AS `CanSet`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='dc96' THEN 1 ELSE 0 END) AS `IsPresent_dc96`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='dim220' THEN 1 ELSE 0 END) AS `IsPresent_dim220`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='ikb' THEN 1 ELSE 0 END) AS `IsPresent_ikb`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='pixelgate' THEN 1 ELSE 0 END) AS `IsPresent_pixelgate`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='mobigate' THEN 1 ELSE 0 END) AS `IsPresent_mobigate`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='netgate' THEN 1 ELSE 0 END) AS `IsPresent_netgate`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='netgate8' THEN 1 ELSE 0 END) AS `IsPresent_netgate8`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='pictgate' THEN 1 ELSE 0 END) AS `IsPresent_pictgate`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='pu24' THEN 1 ELSE 0 END) AS `IsPresent_pu24`,
                   MAX(CASE WHEN typeParameter.`DeviceType`='pu6' THEN 1 ELSE 0 END) AS `IsPresent_pu6`
            FROM `DeviceTypeParameters` AS typeParameter
            GROUP BY typeParameter.`ParameterId`;");

        migrationBuilder.Sql(@"UPDATE `DeviceParameters` AS parameter
            INNER JOIN `_DeviceParameterConsolidation` AS merged ON merged.`ParameterId` = parameter.`Id`
            SET parameter.`CanGet` = merged.`CanGet`,
                parameter.`CanSet` = merged.`CanSet`,
                parameter.`IsPresent_dc96` = merged.`IsPresent_dc96`,
                parameter.`IsPresent_dim220` = merged.`IsPresent_dim220`,
                parameter.`IsPresent_ikb` = merged.`IsPresent_ikb`,
                parameter.`IsPresent_pixelgate` = merged.`IsPresent_pixelgate`,
                parameter.`IsPresent_mobigate` = merged.`IsPresent_mobigate`,
                parameter.`IsPresent_netgate` = merged.`IsPresent_netgate`,
                parameter.`IsPresent_netgate8` = merged.`IsPresent_netgate8`,
                parameter.`IsPresent_pictgate` = merged.`IsPresent_pictgate`,
                parameter.`IsPresent_pu24` = merged.`IsPresent_pu24`,
                parameter.`IsPresent_pu6` = merged.`IsPresent_pu6`;");

        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `_DeviceParameterConsolidation`;");
        migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `_DeviceParameterMergedDescriptions`;");
        migrationBuilder.DropTable(name: "DeviceTypeParameters");

        migrationBuilder.Sql(@"DELETE description FROM `DeviceParameterDescriptions` AS description
            LEFT JOIN `DeviceParameters` AS parameter ON parameter.`DescriptionKey` = description.`Key`
            WHERE parameter.`Id` IS NULL;");

        migrationBuilder.AlterColumn<string>(name: "DescriptionKey", table: "DeviceParameters", type: "varchar(64)", maxLength: 64, nullable: false, oldClrType: typeof(string), oldType: "varchar(64)", oldMaxLength: 64, oldNullable: true);
        migrationBuilder.CreateIndex(name: "IX_DeviceParameters_DescriptionKey", table: "DeviceParameters", column: "DescriptionKey");
        migrationBuilder.AddForeignKey(name: "FK_DeviceParameters_DeviceParameterDescriptions_DescriptionKey", table: "DeviceParameters", column: "DescriptionKey", principalTable: "DeviceParameterDescriptions", principalColumn: "Key", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_DeviceParameters_DeviceParameterDescriptions_DescriptionKey", table: "DeviceParameters");
        migrationBuilder.DropIndex(name: "IX_DeviceParameters_DescriptionKey", table: "DeviceParameters");

        migrationBuilder.CreateTable(name: "DeviceTypeParameters",
            columns: table => new
            {
                DeviceType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                ParameterId = table.Column<long>(type: "bigint", nullable: false),
                DescriptionKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                CanGet = table.Column<bool>(type: "tinyint(1)", nullable: true),
                CanSet = table.Column<bool>(type: "tinyint(1)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DeviceTypeParameters", x => new { x.DeviceType, x.ParameterId });
                table.ForeignKey(name: "FK_DeviceTypeParameters_DeviceParameters_ParameterId", column: x => x.ParameterId, principalTable: "DeviceParameters", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey(name: "FK_DeviceTypeParameters_DeviceParameterDescriptions_DescriptionKey", column: x => x.DescriptionKey, principalTable: "DeviceParameterDescriptions", principalColumn: "Key", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_DeviceTypeParameters_ParameterId", table: "DeviceTypeParameters", column: "ParameterId");
        migrationBuilder.CreateIndex(name: "IX_DeviceTypeParameters_DescriptionKey", table: "DeviceTypeParameters", column: "DescriptionKey");

        migrationBuilder.Sql(@"INSERT INTO `DeviceTypeParameters` (`DeviceType`, `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet`)
            SELECT 'dc96' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_dc96`=1
            UNION ALL
            SELECT 'dim220' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_dim220`=1
            UNION ALL
            SELECT 'ikb' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_ikb`=1
            UNION ALL
            SELECT 'pixelgate' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_pixelgate`=1
            UNION ALL
            SELECT 'mobigate' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_mobigate`=1
            UNION ALL
            SELECT 'netgate' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_netgate`=1
            UNION ALL
            SELECT 'netgate8' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_netgate8`=1
            UNION ALL
            SELECT 'pictgate' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_pictgate`=1
            UNION ALL
            SELECT 'pu24' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_pu24`=1
            UNION ALL
            SELECT 'pu6' AS `DeviceType`, `Id` AS `ParameterId`, `DescriptionKey`, `CanGet`, `CanSet` FROM `DeviceParameters` WHERE `IsPresent_pu6`=1;");

        migrationBuilder.DropColumn(name: "IsPresent_dc96", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_dim220", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_ikb", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_pixelgate", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_mobigate", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_netgate", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_netgate8", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_pictgate", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_pu24", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "IsPresent_pu6", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "CanGet", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "CanSet", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "DescriptionKey", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "ValueRange", table: "DeviceParameters");
    }
}
