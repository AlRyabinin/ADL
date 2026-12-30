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
            DELETE extraLink
              FROM DeviceGroupDevices AS extraLink
              INNER JOIN DeviceGroupDevices AS keeper
                ON keeper.DeviceId = extraLink.DeviceId
               AND keeper.GroupId < extraLink.GroupId;");

        // Сначала создаём новый индекс: старый пока нужен внешнему ключу
        // DeviceGroupDevices.DeviceId -> Devices.Id.
        migrationBuilder.CreateIndex(
            name: "UX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices",
            column: "DeviceId",
            unique: true);

        // Уникальный индекс уже покрывает внешний ключ, поэтому старый индекс
        // можно удалить без нарушения требований MySQL.
        migrationBuilder.DropIndex(
            name: "IX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // При откате сначала восстанавливаем индекс, который может требоваться FK.
        migrationBuilder.CreateIndex(
            name: "IX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices",
            column: "DeviceId");

        migrationBuilder.DropIndex(
            name: "UX_DeviceGroupDevices_DeviceId",
            table: "DeviceGroupDevices");
    }
}