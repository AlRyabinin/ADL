using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdlpLib.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Базовая схема конфигуратора существовала до EF-миграций.
            // CREATE TABLE IF NOT EXISTS позволяет одинаково обработать старую и пустую БД.
            foreach(var sql in AdlpSchemaSql.ForProvider(ActiveProvider))
                migrationBuilder.Sql(sql);

            // Новые справочники, отсутствовавшие в прежней схеме.
            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `Object` (
                `Id` INT NOT NULL AUTO_INCREMENT,
                `name` VARCHAR(255) NOT NULL,
                `regWebUser` VARCHAR(50) NOT NULL,
                `DateRec` DATETIME NULL,
                `DateRecOn` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                PRIMARY KEY (`Id`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `taypeDevices` (
                `PKtaypeDevices` INT NOT NULL AUTO_INCREMENT,
                `Name` VARCHAR(255) NOT NULL,
                `idtxtDCon_txt_name` INT NOT NULL,
                `Brend` ENUM('etc','ADL') NULL DEFAULT 'ADL',
                `typeCodeUnit` CHAR(2) NOT NULL,
                `idtxtDCon_txt_note` INT NULL,
                `regWebUser` VARCHAR(50) NOT NULL,
                `DateRec` DATETIME NULL,
                `DateRecOn` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                PRIMARY KEY (`PKtaypeDevices`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `Users` (
                `Id` INT UNSIGNED NOT NULL AUTO_INCREMENT,
                `Login` VARCHAR(100) NOT NULL,
                `PasswordHash` VARCHAR(500) NOT NULL,
                `FIO` VARCHAR(255) NOT NULL,
                `CreatedAt` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                `UpdatedAt` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                PRIMARY KEY (`Id`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `listSID` (
                `PKlistSID` CHAR(8) NOT NULL,
                `NameObjSID` VARCHAR(64) NULL,
                `idtxtDCon` INT NOT NULL,
                `ObjectId` INT NULL,
                `comment` VARCHAR(255) NULL,
                `regWebUser` VARCHAR(50) NOT NULL,
                `DateRec` DATETIME NULL,
                `DateRecOn` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                PRIMARY KEY (`PKlistSID`),
                CONSTRAINT `FK_listSID_Object_ObjectId`
                    FOREIGN KEY (`ObjectId`) REFERENCES `Object` (`Id`) ON DELETE RESTRICT
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `listUUID` (
                `PKlistUUID` CHAR(36) COLLATE utf8_general_ci NOT NULL,
                `SN` VARCHAR(32) NULL,
                `FKlistSID` CHAR(8) NOT NULL,
                `FKtaypeDevices` INT NOT NULL,
                `NumBlock` INT NULL,
                `idtxtDCon` INT NOT NULL,
                `MAC` CHAR(24) NULL,
                `IP` CHAR(20) NULL,
                `port` INT NULL,
                `comment` VARCHAR(255) NULL,
                `regWebUser` VARCHAR(50) NOT NULL,
                `DateRec` DATETIME NULL,
                `DateRecOn` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                PRIMARY KEY (`PKlistUUID`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `UserPermissions` (
                `Id` INT UNSIGNED NOT NULL AUTO_INCREMENT,
                `UserId` INT UNSIGNED NOT NULL,
                `PermissionCode` VARCHAR(150) NOT NULL,
                PRIMARY KEY (`Id`),
                CONSTRAINT `FK_UserPermissions_Users_UserId`
                    FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            // Существующая Devices имеет INT PK и legacy-поле SID.
            // Добавляем новые nullable-ссылки, не затрагивая старые данные и SID.
            EnsureColumn(migrationBuilder, "Devices", "PKlistSID", "CHAR(8) NULL");
            EnsureColumn(migrationBuilder, "Devices", "PKlistUUID", "CHAR(36) COLLATE utf8_general_ci NULL");

            EnsureForeignKey(
                migrationBuilder, "Devices", "FK_Devices_listSID_PKlistSID",
                "PKlistSID", "listSID", "PKlistSID", "RESTRICT");
            EnsureForeignKey(
                migrationBuilder, "Devices", "FK_Devices_listUUID_PKlistUUID",
                "PKlistUUID", "listUUID", "PKlistUUID", "RESTRICT");

            // DeviceId намеренно INT: таков тип PK в прежней таблице Devices.
            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `DeviceMulticastAddresses` (
                `DeviceId` INT NOT NULL,
                `MultiCastAddress` VARCHAR(15) NOT NULL,
                PRIMARY KEY (`DeviceId`),
                CONSTRAINT `FK_DeviceMulticastAddresses_Devices_DeviceId`
                    FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON DELETE CASCADE
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            migrationBuilder.Sql(@"CREATE TABLE IF NOT EXISTS `DeviceMulticastSubscriptions` (
                `DeviceId` INT NOT NULL,
                `MulticastAddress` VARCHAR(15) NOT NULL,
                PRIMARY KEY (`DeviceId`, `MulticastAddress`),
                CONSTRAINT `FK_DeviceMulticastSubscriptions_Devices_DeviceId`
                    FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON DELETE CASCADE
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;");

            // Индексы создаются по имени, чтобы миграция могла безопасно продолжить
            // работу после частичного выполнения DDL в MySQL.
            EnsureIndex(migrationBuilder, "DeviceGroupDevices", "IX_DeviceGroupDevices_DeviceId", "DeviceId", false);
            EnsureIndex(migrationBuilder, "DeviceMulticastAddresses", "IX_DeviceMulticastAddresses_MultiCastAddress", "MultiCastAddress", true);
            EnsureIndex(migrationBuilder, "Devices", "IX_Devices_PKlistSID", "PKlistSID", false);
            EnsureIndex(migrationBuilder, "Devices", "IX_Devices_PKlistUUID_Block", "PKlistUUID, Block", true);
            EnsureIndex(migrationBuilder, "ExecDeviceChannels", "IX_ExecDeviceChannels_ChannelId", "ChannelId", false);
            EnsureIndex(migrationBuilder, "ExecDeviceStreams", "IX_ExecDeviceStreams_StreamId", "StreamId", false);
            EnsureIndex(migrationBuilder, "listUUID", "UK_listUUID", "FKlistSID, FKtaypeDevices, NumBlock", true);
            EnsureIndex(migrationBuilder, "listUUID", "UX_listUUID_SN_Port", "SN, port", true);
            EnsureIndex(migrationBuilder, "listSID", "IX_listSID_ObjectId", "ObjectId", false);
            EnsureIndex(migrationBuilder, "NetGateChannels", "IX_NetGateChannels_DeviceId", "DeviceId", false);
            EnsureIndex(migrationBuilder, "NetGateConveyors", "IX_NetGateConveyors_DeviceId", "DeviceId", false);
            EnsureIndex(migrationBuilder, "NetGatePictures", "IX_NetGatePictures_DeviceId", "DeviceId", false);
            EnsureIndex(migrationBuilder, "PuDeviceButtons", "IX_PuDeviceButtons_ButtonId", "ButtonId", false);
            EnsureIndex(migrationBuilder, "PuDeviceChannels", "IX_PuDeviceChannels_ChannelId", "ChannelId", false);
            EnsureIndex(migrationBuilder, "PuDeviceGroups", "IX_PuDeviceGroups_GroupId", "GroupId", false);
            EnsureIndex(migrationBuilder, "PuDevicePictures", "IX_PuDevicePictures_PictureId", "PictureId", false);
            EnsureIndex(migrationBuilder, "UserPermissions", "UX_UserPermissions_UserId_PermissionCode", "UserId, PermissionCode", true);
            EnsureIndex(migrationBuilder, "Users", "UX_Users_Login", "Login", true);
        }

        private static void EnsureColumn(
            MigrationBuilder migrationBuilder,
            string table,
            string column,
            string definition)
        {
            string exists = $"SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{table}' AND column_name = '{column}'";
            string create = $"ALTER TABLE `{table}` ADD COLUMN `{column}` {definition}";
            ExecuteIfMissing(migrationBuilder, exists, create);
        }

        private static void EnsureIndex(
            MigrationBuilder migrationBuilder,
            string table,
            string index,
            string columns,
            bool unique)
        {
            string exists = $"SELECT 1 FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = '{table}' AND index_name = '{index}'";
            string kind = unique ? "UNIQUE " : string.Empty;
            string create = $"CREATE {kind}INDEX `{index}` ON `{table}` ({columns})";
            ExecuteIfMissing(migrationBuilder, exists, create);
        }

        private static void EnsureForeignKey(
            MigrationBuilder migrationBuilder,
            string table,
            string constraint,
            string column,
            string principalTable,
            string principalColumn,
            string deleteBehavior)
        {
            string exists = $"SELECT 1 FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = '{table}' AND CONSTRAINT_NAME = '{constraint}' AND CONSTRAINT_TYPE = 'FOREIGN KEY'";
            string create = $"ALTER TABLE `{table}` ADD CONSTRAINT `{constraint}` FOREIGN KEY (`{column}`) REFERENCES `{principalTable}` (`{principalColumn}`) ON DELETE {deleteBehavior}";
            ExecuteIfMissing(migrationBuilder, exists, create);
        }

        private static void ExecuteIfMissing(
            MigrationBuilder migrationBuilder,
            string existsQuery,
            string createSql)
        {
            string escapedCreateSql = createSql.Replace("'", "''", StringComparison.Ordinal);
            migrationBuilder.Sql($@"
                SET @adl_migration_ddl = IF(
                    EXISTS({existsQuery}),
                    'SELECT 1',
                    '{escapedCreateSql}');
                PREPARE adl_migration_stmt FROM @adl_migration_ddl;
                EXECUTE adl_migration_stmt;
                DEALLOCATE PREPARE adl_migration_stmt;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Это миграция принятия существующей схемы. Таблицы могут содержать
            // рабочие конфигурации и аудиторские данные, поэтому откат не удаляет их.
        }
    }
}
