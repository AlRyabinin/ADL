using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <summary>Добавляет справочник разрешённых MAC-диапазонов ADL.</summary>
[DbContext(typeof(AdlpDbContext))]
[Migration("20261224120000_AddMacAddressRanges")]
public sealed class AddMacAddressRanges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MacAddressRanges",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                AssignmentType = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                Prefix = table.Column<string>(type: "varchar(17)", maxLength: 17, nullable: false),
                StartAddress = table.Column<long>(type: "bigint", nullable: false),
                EndAddress = table.Column<long>(type: "bigint", nullable: false),
                IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: true),
                Description = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MacAddressRanges", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MacAddressRanges_IsEnabled",
            table: "MacAddressRanges",
            column: "IsEnabled");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "MacAddressRanges");
    }
}
