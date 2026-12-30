using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations;

/// <summary>
/// Ограничивает принадлежность устройства одной группой.
/// Если в существующей БД есть повторные связи, сохраняет связь с группой
/// с наименьшим Id, остальные связи удаляет.
/// </summary>
[DbContext(typeof(AdlpDbContext))]
[Migration("20261230133000_RestrictDeviceToSingleGroup")]
public sealed class RestrictDeviceToSingleGroup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // DeviceGroupDevices раньше допускала несколько групп для одного DeviceId.
        // Перед созданием уникального индекса оставляем одну детерминированную связь.
        migrationBuilder.Sql(@"
            DELETE duplicate
              FROM DeviceGroupDevices duplicate
              INNER JOIN DeviceGroupDevices retained
                ON retained.DeviceId = duplicate.DeviceId
               AND retained.GroupId < duplicate.GroupId;");

        migrationBuilder.DropIndex(
            name: "IX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices");

        migrationBuilder.CreateIndex(
            name: "UX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices",
            column: "DeviceId",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices");

        migrationBuilder.CreateIndex(
            name: "IX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices",
            column: "DeviceId");
    }
}