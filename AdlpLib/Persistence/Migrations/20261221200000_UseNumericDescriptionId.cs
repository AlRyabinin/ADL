using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <inheritdoc />
public partial class UseNumericDescriptionId : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Сначала снимаем старую связь, чтобы MySQL разрешил заменить PK справочника.
        migrationBuilder.DropForeignKey(
            name: "FK_DP_DPD_DescKey",
            table: "DeviceParameters");
        migrationBuilder.DropIndex(
            name: "IX_DeviceParameters_DescriptionKey",
            table: "DeviceParameters");

        // Преобразуем справочник описаний: добавляем числовой PK,
        // сохраняя старый Key до переноса всех внешних ссылок.
        migrationBuilder.Sql(@"ALTER TABLE `DeviceParameterDescriptions`
            ADD COLUMN `Id` INT NOT NULL AUTO_INCREMENT FIRST,
            DROP PRIMARY KEY,
            ADD PRIMARY KEY (`Id`);");

        migrationBuilder.AddColumn<int>(
            name: "DescriptionId",
            table: "DeviceParameters",
            type: "int",
            nullable: true);

        migrationBuilder.Sql(@"UPDATE `DeviceParameters` AS parameter
            INNER JOIN `DeviceParameterDescriptions` AS description
                ON description.`Key` = parameter.`DescriptionKey`
            SET parameter.`DescriptionId` = description.`Id`;");

        migrationBuilder.AlterColumn<int>(
            name: "DescriptionId",
            table: "DeviceParameters",
            type: "int",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "int",
            oldNullable: true);

        migrationBuilder.DropColumn(
            name: "DescriptionKey",
            table: "DeviceParameters");

        migrationBuilder.DropColumn(
            name: "Key",
            table: "DeviceParameterDescriptions");

        migrationBuilder.CreateIndex(
            name: "IX_DeviceParameters_DescriptionId",
            table: "DeviceParameters",
            column: "DescriptionId");

        migrationBuilder.AddForeignKey(
            name: "FK_DP_DPD_DescriptionId",
            table: "DeviceParameters",
            column: "DescriptionId",
            principalTable: "DeviceParameterDescriptions",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Key",
            table: "DeviceParameterDescriptions",
            type: "varchar(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.Sql(@"UPDATE `DeviceParameterDescriptions`
            SET `Key` = LOWER(SHA2(`Description`, 256));");

        migrationBuilder.AlterColumn<string>(
            name: "Key",
            table: "DeviceParameterDescriptions",
            type: "varchar(64)",
            maxLength: 64,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "varchar(64)",
            oldMaxLength: 64,
            oldNullable: true);

        migrationBuilder.AddUniqueConstraint(
            name: "AK_DeviceParameterDescriptions_Key",
            table: "DeviceParameterDescriptions",
            column: "Key");

        migrationBuilder.AddColumn<string>(
            name: "DescriptionKey",
            table: "DeviceParameters",
            type: "varchar(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.Sql(@"UPDATE `DeviceParameters` AS parameter
            INNER JOIN `DeviceParameterDescriptions` AS description
                ON description.`Id` = parameter.`DescriptionId`
            SET parameter.`DescriptionKey` = description.`Key`;");

        migrationBuilder.DropForeignKey(
            name: "FK_DP_DPD_DescriptionId",
            table: "DeviceParameters");
        migrationBuilder.DropIndex(
            name: "IX_DeviceParameters_DescriptionId",
            table: "DeviceParameters");

        migrationBuilder.AlterColumn<string>(
            name: "DescriptionKey",
            table: "DeviceParameters",
            type: "varchar(64)",
            maxLength: 64,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "varchar(64)",
            oldMaxLength: 64,
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_DeviceParameters_DescriptionKey",
            table: "DeviceParameters",
            column: "DescriptionKey");

        migrationBuilder.AddForeignKey(
            name: "FK_DP_DPD_DescKey",
            table: "DeviceParameters",
            column: "DescriptionKey",
            principalTable: "DeviceParameterDescriptions",
            principalColumn: "Key",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql(@"ALTER TABLE `DeviceParameterDescriptions`
            DROP PRIMARY KEY,
            DROP COLUMN `Id`,
            ADD PRIMARY KEY (`Key`);");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_DeviceParameterDescriptions_Key",
            table: "DeviceParameterDescriptions");

        migrationBuilder.DropColumn(
            name: "DescriptionId",
            table: "DeviceParameters");
    }
}
