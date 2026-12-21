using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <inheritdoc />
public partial class AddDeviceParameterAccessFlags : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "CanGet", table: "DeviceParameters", type: "tinyint(1)", nullable: true);
        migrationBuilder.AddColumn<bool>(name: "CanSet", table: "DeviceParameters", type: "tinyint(1)", nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "CanGet", table: "DeviceParameters");
        migrationBuilder.DropColumn(name: "CanSet", table: "DeviceParameters");
    }
}
