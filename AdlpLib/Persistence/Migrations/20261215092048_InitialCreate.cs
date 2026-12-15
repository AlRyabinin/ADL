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
            migrationBuilder.AlterDatabase()
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "_audit_context",
                columns: table => new
                {
                    key = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    value = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK__audit_context", x => x.key);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DeviceGroups",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedBy = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceGroups", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ExecChannels",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Local = table.Column<int>(type: "int", nullable: false),
                    GlobalIndex = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Control = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false, defaultValue: "adlp")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Wide = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: false),
                    Patch = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Preheat = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    LimitValue = table.Column<int>(type: "int", nullable: false, defaultValue: 100),
                    Curve = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    SwitchDelay = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecChannels", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ExecStreams",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    StreamIndex = table.Column<int>(type: "int", nullable: false),
                    Protocol = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "нет")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Universe = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Address = table.Column<int>(type: "int", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecStreams", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "listUUID",
                columns: table => new
                {
                    PKlistUUID = table.Column<string>(type: "char(36)", fixedLength: true, maxLength: 36, nullable: false, collation: "utf8_general_ci"),
                    SN = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FKlistSID = table.Column<string>(type: "char(8)", fixedLength: true, maxLength: 8, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FKtaypeDevices = table.Column<int>(type: "int", nullable: false),
                    NumBlock = table.Column<int>(type: "int", nullable: true),
                    idtxtDCon = table.Column<int>(type: "int", nullable: false),
                    MAC = table.Column<string>(type: "char(24)", fixedLength: true, maxLength: 24, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IP = table.Column<string>(type: "char(20)", fixedLength: true, maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    port = table.Column<int>(type: "int", nullable: true),
                    comment = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    regWebUser = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DateRec = table.Column<DateTime>(type: "datetime", nullable: true),
                    DateRecOn = table.Column<DateTime>(type: "timestamp", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP")
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.ComputedColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listUUID", x => x.PKlistUUID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Object",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    regWebUser = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DateRec = table.Column<DateTime>(type: "datetime", nullable: true),
                    DateRecOn = table.Column<DateTime>(type: "timestamp", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP")
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.ComputedColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Object", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuButtons",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Local = table.Column<int>(type: "int", nullable: false),
                    Page = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    LocalChannel = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    PosX = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    PosY = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Icon = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Color = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuButtons", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuChannels",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Local = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AdlpIndex = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Type = table.Column<int>(type: "int", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuChannels", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuGroups",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Local = table.Column<int>(type: "int", nullable: false),
                    AdlpIndex = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuGroups", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuPictures",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Local = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuPictures", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "taypeDevices",
                columns: table => new
                {
                    PKtaypeDevices = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    idtxtDCon_txt_name = table.Column<int>(type: "int", nullable: false),
                    Brend = table.Column<string>(type: "enum('etc','ADL')", nullable: true, defaultValue: "ADL")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    typeCodeUnit = table.Column<string>(type: "char(2)", fixedLength: true, maxLength: 2, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    idtxtDCon_txt_note = table.Column<int>(type: "int", nullable: true),
                    regWebUser = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DateRec = table.Column<DateTime>(type: "datetime", nullable: true),
                    DateRecOn = table.Column<DateTime>(type: "timestamp", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP")
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.ComputedColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taypeDevices", x => x.PKtaypeDevices);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<uint>(type: "int unsigned", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Login = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PasswordHash = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FIO = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP")
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.ComputedColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "listSID",
                columns: table => new
                {
                    PKlistSID = table.Column<string>(type: "char(8)", fixedLength: true, maxLength: 8, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    NameObjSID = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    idtxtDCon = table.Column<int>(type: "int", nullable: false),
                    ObjectId = table.Column<int>(type: "int", nullable: true),
                    comment = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    regWebUser = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DateRec = table.Column<DateTime>(type: "datetime", nullable: true),
                    DateRecOn = table.Column<DateTime>(type: "timestamp", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP")
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.ComputedColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listSID", x => x.PKlistSID);
                    table.ForeignKey(
                        name: "FK_listSID_Object_ObjectId",
                        column: x => x.ObjectId,
                        principalTable: "Object",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuGroupChannels",
                columns: table => new
                {
                    GroupId = table.Column<long>(type: "bigint", nullable: false),
                    Slot = table.Column<int>(type: "int", nullable: false),
                    ChannelAdlpIndex = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuGroupChannels", x => new { x.GroupId, x.Slot });
                    table.ForeignKey(
                        name: "FK_PuGroupChannels_PuGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "PuGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "UserPermissions",
                columns: table => new
                {
                    Id = table.Column<uint>(type: "int unsigned", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<uint>(type: "int unsigned", nullable: false),
                    PermissionCode = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserPermissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserPermissions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ConfigType = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DeviceType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PKlistSID = table.Column<string>(type: "char(8)", fixedLength: true, maxLength: 8, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PKlistUUID = table.Column<string>(type: "char(36)", fixedLength: true, maxLength: 36, nullable: true, collation: "utf8_general_ci"),
                    Mac = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Ip = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Mask = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Gateway = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Block = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedBy = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Devices_listSID_PKlistSID",
                        column: x => x.PKlistSID,
                        principalTable: "listSID",
                        principalColumn: "PKlistSID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Devices_listUUID_PKlistUUID",
                        column: x => x.PKlistUUID,
                        principalTable: "listUUID",
                        principalColumn: "PKlistUUID",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DeviceGroupDevices",
                columns: table => new
                {
                    GroupId = table.Column<long>(type: "bigint", nullable: false),
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceGroupDevices", x => new { x.GroupId, x.DeviceId });
                    table.ForeignKey(
                        name: "FK_DeviceGroupDevices_DeviceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "DeviceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceGroupDevices_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DeviceMulticastAddresses",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    MultiCastAddress = table.Column<string>(type: "varchar(15)", maxLength: 15, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceMulticastAddresses", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_DeviceMulticastAddresses_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DeviceMulticastSubscriptions",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    MulticastAddress = table.Column<string>(type: "varchar(15)", maxLength: 15, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceMulticastSubscriptions", x => new { x.DeviceId, x.MulticastAddress });
                    table.ForeignKey(
                        name: "FK_DeviceMulticastSubscriptions_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ExecDeviceChannels",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    ChannelId = table.Column<long>(type: "bigint", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecDeviceChannels", x => new { x.DeviceId, x.ChannelId });
                    table.ForeignKey(
                        name: "FK_ExecDeviceChannels_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExecDeviceChannels_ExecChannels_ChannelId",
                        column: x => x.ChannelId,
                        principalTable: "ExecChannels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ExecDevices",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    BaseChannel = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecDevices", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_ExecDevices_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ExecDeviceStreams",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    StreamId = table.Column<long>(type: "bigint", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecDeviceStreams", x => new { x.DeviceId, x.StreamId });
                    table.ForeignKey(
                        name: "FK_ExecDeviceStreams_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExecDeviceStreams_ExecStreams_StreamId",
                        column: x => x.StreamId,
                        principalTable: "ExecStreams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "NetGateChannels",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    Local = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, defaultValue: "")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AdlpIndex = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetGateChannels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetGateChannels_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "NetGateConveyors",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    Local = table.Column<int>(type: "int", nullable: false),
                    SourceAProtocol = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "нет")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    SourceAUniverse = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    SourceBProtocol = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "нет")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    SourceBUniverse = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    SourceCProtocol = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "нет")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    SourceCUniverse = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    DestinationProtocol = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "нет")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DestinationUniverse = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    SourceSelect = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    SumType = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Frequency = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Recordable = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: false),
                    Timeouted = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: false),
                    RdmEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: false),
                    SumBFrom = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    SumBTo = table.Column<int>(type: "int", nullable: false, defaultValue: 255),
                    SumCFrom = table.Column<int>(type: "int", nullable: false, defaultValue: 256),
                    SumCTo = table.Column<int>(type: "int", nullable: false, defaultValue: 511)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetGateConveyors", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetGateConveyors_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "NetGateDevices",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    ConveyorCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetGateDevices", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_NetGateDevices_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "NetGatePictures",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    Local = table.Column<int>(type: "int", nullable: false),
                    Picture = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    FadeIn = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    FadeOut = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Mux1 = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Mux2 = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Mux3 = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Mux4 = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NetGatePictures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NetGatePictures_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuDeviceButtons",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    ButtonId = table.Column<long>(type: "bigint", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuDeviceButtons", x => new { x.DeviceId, x.ButtonId });
                    table.ForeignKey(
                        name: "FK_PuDeviceButtons_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PuDeviceButtons_PuButtons_ButtonId",
                        column: x => x.ButtonId,
                        principalTable: "PuButtons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuDeviceChannels",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    ChannelId = table.Column<long>(type: "bigint", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuDeviceChannels", x => new { x.DeviceId, x.ChannelId });
                    table.ForeignKey(
                        name: "FK_PuDeviceChannels_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PuDeviceChannels_PuChannels_ChannelId",
                        column: x => x.ChannelId,
                        principalTable: "PuChannels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuDeviceGroups",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    GroupId = table.Column<long>(type: "bigint", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuDeviceGroups", x => new { x.DeviceId, x.GroupId });
                    table.ForeignKey(
                        name: "FK_PuDeviceGroups_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PuDeviceGroups_PuGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "PuGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuDevicePictures",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    PictureId = table.Column<long>(type: "bigint", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuDevicePictures", x => new { x.DeviceId, x.PictureId });
                    table.ForeignKey(
                        name: "FK_PuDevicePictures_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PuDevicePictures_PuPictures_PictureId",
                        column: x => x.PictureId,
                        principalTable: "PuPictures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuDevices",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false, defaultValue: 5),
                    PictureSwitchTime = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    PageCount = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    SwapX = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    SwapY = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Brightness = table.Column<int>(type: "int", nullable: false, defaultValue: 100),
                    BrightnessSleep = table.Column<int>(type: "int", nullable: false, defaultValue: 100),
                    SleepTimeout = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuDevices", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_PuDevices_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ExecChannelStreams",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    ChannelId = table.Column<long>(type: "bigint", nullable: false),
                    StreamIndex = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecChannelStreams", x => new { x.DeviceId, x.ChannelId });
                    table.ForeignKey(
                        name: "FK_ExecChannelStreams_ExecDeviceChannels_DeviceId_ChannelId",
                        columns: x => new { x.DeviceId, x.ChannelId },
                        principalTable: "ExecDeviceChannels",
                        principalColumns: new[] { "DeviceId", "ChannelId" },
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PuButtonChannels",
                columns: table => new
                {
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    ButtonId = table.Column<long>(type: "bigint", nullable: false),
                    ChannelLocal = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PuButtonChannels", x => new { x.DeviceId, x.ButtonId });
                    table.ForeignKey(
                        name: "FK_PuButtonChannels_PuDeviceButtons_DeviceId_ButtonId",
                        columns: x => new { x.DeviceId, x.ButtonId },
                        principalTable: "PuDeviceButtons",
                        principalColumns: new[] { "DeviceId", "ButtonId" },
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceGroupDevices_DeviceId",
                table: "DeviceGroupDevices",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceMulticastAddresses_MultiCastAddress",
                table: "DeviceMulticastAddresses",
                column: "MultiCastAddress",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_PKlistSID",
                table: "Devices",
                column: "PKlistSID");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_PKlistUUID_Block",
                table: "Devices",
                columns: new[] { "PKlistUUID", "Block" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExecDeviceChannels_ChannelId",
                table: "ExecDeviceChannels",
                column: "ChannelId");

            migrationBuilder.CreateIndex(
                name: "IX_ExecDeviceStreams_StreamId",
                table: "ExecDeviceStreams",
                column: "StreamId");

            migrationBuilder.CreateIndex(
                name: "UK_listUUID",
                table: "listUUID",
                columns: new[] { "FKlistSID", "FKtaypeDevices", "NumBlock" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_listUUID_SN_Port",
                table: "listUUID",
                columns: new[] { "SN", "port" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_listSID_ObjectId",
                table: "listSID",
                column: "ObjectId");

            migrationBuilder.CreateIndex(
                name: "IX_NetGateChannels_DeviceId",
                table: "NetGateChannels",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_NetGateConveyors_DeviceId",
                table: "NetGateConveyors",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_NetGatePictures_DeviceId",
                table: "NetGatePictures",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_PuDeviceButtons_ButtonId",
                table: "PuDeviceButtons",
                column: "ButtonId");

            migrationBuilder.CreateIndex(
                name: "IX_PuDeviceChannels_ChannelId",
                table: "PuDeviceChannels",
                column: "ChannelId");

            migrationBuilder.CreateIndex(
                name: "IX_PuDeviceGroups_GroupId",
                table: "PuDeviceGroups",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_PuDevicePictures_PictureId",
                table: "PuDevicePictures",
                column: "PictureId");

            migrationBuilder.CreateIndex(
                name: "UX_UserPermissions_UserId_PermissionCode",
                table: "UserPermissions",
                columns: new[] { "UserId", "PermissionCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Users_Login",
                table: "Users",
                column: "Login",
                unique: true);

            // Stable base device types for new installations. Their IDs are intentionally
            // fixed because the ADL UUID generator incorporates PKtaypeDevices.
            migrationBuilder.InsertData(
                table: "taypeDevices",
                columns: new[] { "PKtaypeDevices", "Name", "idtxtDCon_txt_name", "Brend", "typeCodeUnit", "regWebUser" },
                values: new object[,]
                {
                    { 1, "IKB24", 10000, "ADL", "00", "ADL.Server" },
                    { 2, "PU24", 10000, "ADL", "02", "ADL.Server" },
                    { 3, "PU24C", 10000, "ADL", "02", "ADL.Server" },
                    { 4, "PU6", 10000, "ADL", "00", "ADL.Server" },
                    { 5, "DC96", 10000, "ADL", "00", "ADL.Server" },
                    { 6, "NET GATE", 10000, "ADL", "00", "ADL.Server" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "_audit_context");

            migrationBuilder.DropTable(
                name: "DeviceGroupDevices");

            migrationBuilder.DropTable(
                name: "DeviceMulticastAddresses");

            migrationBuilder.DropTable(
                name: "DeviceMulticastSubscriptions");

            migrationBuilder.DropTable(
                name: "ExecChannelStreams");

            migrationBuilder.DropTable(
                name: "ExecDevices");

            migrationBuilder.DropTable(
                name: "ExecDeviceStreams");

            migrationBuilder.DropTable(
                name: "NetGateChannels");

            migrationBuilder.DropTable(
                name: "NetGateConveyors");

            migrationBuilder.DropTable(
                name: "NetGateDevices");

            migrationBuilder.DropTable(
                name: "NetGatePictures");

            migrationBuilder.DropTable(
                name: "PuButtonChannels");

            migrationBuilder.DropTable(
                name: "PuDeviceChannels");

            migrationBuilder.DropTable(
                name: "PuDeviceGroups");

            migrationBuilder.DropTable(
                name: "PuDevicePictures");

            migrationBuilder.DropTable(
                name: "PuDevices");

            migrationBuilder.DropTable(
                name: "PuGroupChannels");

            migrationBuilder.DropTable(
                name: "taypeDevices");

            migrationBuilder.DropTable(
                name: "UserPermissions");

            migrationBuilder.DropTable(
                name: "DeviceGroups");

            migrationBuilder.DropTable(
                name: "ExecDeviceChannels");

            migrationBuilder.DropTable(
                name: "ExecStreams");

            migrationBuilder.DropTable(
                name: "PuDeviceButtons");

            migrationBuilder.DropTable(
                name: "PuChannels");

            migrationBuilder.DropTable(
                name: "PuPictures");

            migrationBuilder.DropTable(
                name: "PuGroups");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "ExecChannels");

            migrationBuilder.DropTable(
                name: "Devices");

            migrationBuilder.DropTable(
                name: "PuButtons");

            migrationBuilder.DropTable(
                name: "listSID");

            migrationBuilder.DropTable(
                name: "listUUID");

            migrationBuilder.DropTable(
                name: "Object");
        }
    }
}
