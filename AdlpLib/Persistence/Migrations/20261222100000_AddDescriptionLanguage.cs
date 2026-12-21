using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <summary>Добавляет язык для текстовых описаний параметров.</summary>
[DbContext(typeof(AdlpDbContext))]
[Migration("20261222100000_AddDescriptionLanguage")]
public sealed class AddDescriptionLanguage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Language",
            table: "DeviceParameterDescriptions",
            type: "varchar(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "РУ");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Language",
            table: "DeviceParameterDescriptions");
    }
}
