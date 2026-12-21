using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <inheritdoc />
public partial class AddDeviceParameterObjectType : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DeviceParameters_DeviceCode_Index",
            table: "DeviceParameters");

        migrationBuilder.AddColumn<string>(
            name: "ObjectType",
            table: "DeviceParameters",
            type: "varchar(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "DEVICE")
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_DeviceParameters_DeviceCode_ObjectType_Index",
            table: "DeviceParameters",
            columns: new[] { "DeviceCode", "ObjectType", "ParameterIndex" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DeviceParameters_DeviceCode_ObjectType_Index",
            table: "DeviceParameters");

        migrationBuilder.DropColumn(
            name: "ObjectType",
            table: "DeviceParameters");

        migrationBuilder.CreateIndex(
            name: "IX_DeviceParameters_DeviceCode_Index",
            table: "DeviceParameters",
            columns: new[] { "DeviceCode", "ParameterIndex" },
            unique: true);
    }
}
