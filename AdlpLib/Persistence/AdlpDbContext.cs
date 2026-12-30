using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AdlpLib.Persistence;

/// <summary>EF Core context for the ADL database.</summary>
public sealed class AdlpDbContext : DbContext
{
    public AdlpDbContext(DbContextOptions<AdlpDbContext> options) : base(options) { }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.LogTo(
            message => System.Diagnostics.Debug.WriteLine(message),
            LogLevel.Information);
    }

    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<UserPermissionEntity> UserPermissions => Set<UserPermissionEntity>();
    public DbSet<DeviceEntity> Devices => Set<DeviceEntity>();
    public DbSet<DeviceParameterEntity> DeviceParameters => Set<DeviceParameterEntity>();
    public DbSet<DeviceParameterDescriptionEntity> DeviceParameterDescriptions => Set<DeviceParameterDescriptionEntity>();
    public DbSet<ListSidEntity> ListSids => Set<ListSidEntity>();
    public DbSet<ObjectEntity> Objects => Set<ObjectEntity>();
    public DbSet<ListUuidEntity> ListUuids => Set<ListUuidEntity>();
    public DbSet<TaypeDeviceEntity> TaypeDevices => Set<TaypeDeviceEntity>();
    public DbSet<DeviceMulticastAddressEntity> DeviceMulticastAddresses => Set<DeviceMulticastAddressEntity>();
    public DbSet<DeviceMulticastSubscriptionEntity> DeviceMulticastSubscriptions => Set<DeviceMulticastSubscriptionEntity>();
    public DbSet<PuDeviceEntity> PuDevices => Set<PuDeviceEntity>();
    public DbSet<PuChannelEntity> PuChannels => Set<PuChannelEntity>();
    public DbSet<PuDeviceChannelEntity> PuDeviceChannels => Set<PuDeviceChannelEntity>();
    public DbSet<PuGroupEntity> PuGroups => Set<PuGroupEntity>();
    public DbSet<PuDeviceGroupEntity> PuDeviceGroups => Set<PuDeviceGroupEntity>();
    public DbSet<PuGroupChannelEntity> PuGroupChannels => Set<PuGroupChannelEntity>();
    public DbSet<PuPictureEntity> PuPictures => Set<PuPictureEntity>();
    public DbSet<PuDevicePictureEntity> PuDevicePictures => Set<PuDevicePictureEntity>();
    public DbSet<PuButtonEntity> PuButtons => Set<PuButtonEntity>();
    public DbSet<PuDeviceButtonEntity> PuDeviceButtons => Set<PuDeviceButtonEntity>();
    public DbSet<PuButtonChannelEntity> PuButtonChannels => Set<PuButtonChannelEntity>();
    public DbSet<ExecDeviceEntity> ExecDevices => Set<ExecDeviceEntity>();
    public DbSet<ExecStreamEntity> ExecStreams => Set<ExecStreamEntity>();
    public DbSet<ExecDeviceStreamEntity> ExecDeviceStreams => Set<ExecDeviceStreamEntity>();
    public DbSet<ExecChannelEntity> ExecChannels => Set<ExecChannelEntity>();
    public DbSet<ExecDeviceChannelEntity> ExecDeviceChannels => Set<ExecDeviceChannelEntity>();
    public DbSet<ExecChannelStreamEntity> ExecChannelStreams => Set<ExecChannelStreamEntity>();
    public DbSet<AuditContextEntity> AuditContext => Set<AuditContextEntity>();
    public DbSet<NetGateDeviceEntity> NetGateDevices => Set<NetGateDeviceEntity>();
    public DbSet<NetGateConveyorEntity> NetGateConveyors => Set<NetGateConveyorEntity>();
    public DbSet<NetGateChannelEntity> NetGateChannels => Set<NetGateChannelEntity>();
    public DbSet<NetGatePictureEntity> NetGatePictures => Set<NetGatePictureEntity>();
    public DbSet<DeviceGroupEntity> DeviceGroups => Set<DeviceGroupEntity>();
    public DbSet<DeviceGroupDeviceEntity> DeviceGroupDevices => Set<DeviceGroupDeviceEntity>();
    public DbSet<MacAddressRangeEntity> MacAddressRanges => Set<MacAddressRangeEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var isMySql = Database.ProviderName?.Contains("MySql") == true;

        ConfigureModel(modelBuilder, isMySql);
        ConfigureUsers(modelBuilder, isMySql);

        base.OnModelCreating(modelBuilder);
    }

    /// <summary>
    /// Настройка таблиц пользователей и их разрешений. 
    /// </summary>
    private static void ConfigureUsers(
        ModelBuilder modelBuilder,
        bool isMySql)
    {
        var dateTimeType = isMySql ? "datetime" : "TEXT";

        modelBuilder.Entity<UserEntity>(entity =>
        {
            entity.ToTable("Users");

            entity.HasKey(x => x.Id);

            var id = entity.Property(x => x.Id)
                .ValueGeneratedOnAdd();

            if(isMySql)
                id.HasColumnType("int unsigned");
            else
                id.HasConversion<long>().HasColumnType("INTEGER");

            entity.Property(x => x.Login)
                .HasMaxLength(100)
                .IsRequired();

            entity.HasIndex(x => x.Login)
                .IsUnique()
                .HasDatabaseName("UX_Users_Login");

            entity.Property(x => x.PasswordHash)
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(x => x.FIO)
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnType(dateTimeType)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .ValueGeneratedOnAdd();

            var updatedAt = entity.Property(x => x.UpdatedAt)
                .HasColumnType(dateTimeType);

            if(isMySql)
            {
                updatedAt
                    .HasDefaultValueSql(
                        "CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP")
                    .ValueGeneratedOnAddOrUpdate();
            }
            else
            {
                updatedAt.HasDefaultValueSql("CURRENT_TIMESTAMP");
            }
        });

        modelBuilder.Entity<UserPermissionEntity>(entity =>
        {
            entity.ToTable("UserPermissions");

            entity.HasKey(x => x.Id);

            var id = entity.Property(x => x.Id)
                .ValueGeneratedOnAdd();

            if(isMySql)
                id.HasColumnType("int unsigned");
            else
                id.HasConversion<long>().HasColumnType("INTEGER");

            var userId = entity.Property(x => x.UserId)
                .IsRequired();

            if(isMySql)
                userId.HasColumnType("int unsigned");
            else
                userId.HasConversion<long>().HasColumnType("INTEGER");

            entity.Property(x => x.PermissionCode)
                .HasMaxLength(150)
                .IsRequired();

            entity.HasIndex(x => new
            {
                x.UserId,
                x.PermissionCode
            })
                .IsUnique()
                .HasDatabaseName(
                    "UX_UserPermissions_UserId_PermissionCode");

            entity.HasOne(x => x.User)
                .WithMany(x => x.Permissions)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    internal static void ConfigureModel(ModelBuilder modelBuilder, bool isMySql)
    {
        modelBuilder.Entity<ListSidEntity>(entity =>
        {
            entity.ToTable("listSID");

            entity.HasKey(x => x.PkListSid);

            entity.Property(x => x.PkListSid)
                .HasColumnName("PKlistSID")
                .HasColumnType("char(8)")
                .HasMaxLength(8)
                .IsFixedLength()
                .IsRequired();

            entity.Property(x => x.NameObjSid)
                .HasColumnName("NameObjSID")
                .HasMaxLength(64)
                .IsRequired(false);

            entity.Property(x => x.IdTxtDCon)
                .HasColumnName("idtxtDCon")
                .IsRequired();

            entity.Property(x => x.Comment)
                .HasColumnName("comment")
                .HasMaxLength(255)
                .IsRequired(false);

            entity.Property(x => x.RegWebUser)
                .HasColumnName("regWebUser")
                .HasMaxLength(50)
                .IsRequired();

            var dateRec = entity.Property(x => x.DateRec)
                .HasColumnName("DateRec")
                .IsRequired(false);

            if(isMySql)
                dateRec.HasColumnType("datetime");
            else
                dateRec.HasColumnType("TEXT");

            var dateRecOn = entity.Property(x => x.DateRecOn)
                .HasColumnName("DateRecOn")
                .IsRequired();

            if(isMySql)
                dateRecOn
                    .HasColumnType("timestamp")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP");
            else
                dateRecOn
                    .HasColumnType("TEXT")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

            dateRecOn.ValueGeneratedOnAddOrUpdate();

            entity.Property(x => x.ObjectId).HasColumnName("ObjectId").IsRequired(false);
            entity.HasOne(x => x.ObjectRecord).WithMany()
                  .HasForeignKey(x => x.ObjectId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ObjectEntity>(entity =>
        {
            entity.ToTable("Object");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .ValueGeneratedOnAdd();

            entity.Property(x => x.Name)
                .HasColumnName("name")
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(x => x.RegWebUser)
                .HasColumnName("regWebUser")
                .HasMaxLength(50)
                .IsRequired();

            var dateRec = entity.Property(x => x.DateRec)
                .HasColumnName("DateRec")
                .IsRequired(false);

            if(isMySql)
                dateRec.HasColumnType("datetime");
            else
                dateRec.HasColumnType("TEXT");

            var dateRecOn = entity.Property(x => x.DateRecOn)
                .HasColumnName("DateRecOn");

            if(isMySql)
                dateRecOn
                    .HasColumnType("timestamp")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP");
            else
                dateRecOn
                    .HasColumnType("TEXT")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

            dateRecOn.ValueGeneratedOnAddOrUpdate();
        });

        modelBuilder.Entity<ListUuidEntity>(entity =>
        {
            entity.ToTable("listUUID");

            entity.HasKey(x => x.PkListUuid);

            var pkListUuid = entity.Property(x => x.PkListUuid)
                .HasColumnName("PKlistUUID")
                .HasMaxLength(36)
                .IsFixedLength()
                .IsRequired();

            if(isMySql)
                pkListUuid.UseCollation("utf8_general_ci");

            entity.Property(x => x.Sn)
                .HasColumnName("SN")
                .HasMaxLength(32)
                .IsRequired(false);

            entity.Property(x => x.FkListSid)
                .HasColumnName("FKlistSID")
                .HasColumnType("char(8)")
                .HasMaxLength(8)
                .IsFixedLength()
                .IsRequired();

            entity.Property(x => x.FkTypeDevices)
                .HasColumnName("FKtaypeDevices")
                .IsRequired();

            entity.Property(x => x.NumBlock)
                .HasColumnName("NumBlock")
                .IsRequired(false);

            entity.Property(x => x.IdTxtDCon)
                .HasColumnName("idtxtDCon")
                .IsRequired();

            entity.Property(x => x.Mac)
                .HasColumnName("MAC")
                .HasColumnType("char(24)")
                .HasMaxLength(24)
                .IsFixedLength()
                .IsRequired(false);

            entity.Property(x => x.Ip)
                .HasColumnName("IP")
                .HasColumnType("char(20)")
                .HasMaxLength(20)
                .IsFixedLength()
                .IsRequired(false);

            entity.Property(x => x.Port)
                .HasColumnName("port")
                .IsRequired(false);

            entity.Property(x => x.Comment)
                .HasColumnName("comment")
                .HasMaxLength(255)
                .IsRequired(false);

            entity.Property(x => x.RegWebUser)
                .HasColumnName("regWebUser")
                .HasMaxLength(50)
                .IsRequired();

            var dateRec = entity.Property(x => x.DateRec)
                .HasColumnName("DateRec")
                .IsRequired(false);

            if(isMySql)
                dateRec.HasColumnType("datetime");
            else
                dateRec.HasColumnType("TEXT");

            var dateRecOn = entity.Property(x => x.DateRecOn)
                .HasColumnName("DateRecOn")
                .IsRequired();

            if(isMySql)
                dateRecOn
                    .HasColumnType("timestamp")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP");
            else
                dateRecOn
                    .HasColumnType("TEXT")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

            dateRecOn.ValueGeneratedOnAddOrUpdate();

            entity.HasIndex(x => new { x.FkListSid, x.FkTypeDevices, x.NumBlock })
                .IsUnique()
                .HasDatabaseName("UK_listUUID");

            entity.HasIndex(x => new { x.Sn, x.Port })
                .IsUnique()
                .HasDatabaseName("UX_listUUID_SN_Port");
        });

        modelBuilder.Entity<DeviceEntity>(entity =>
        {
            entity.ToTable("Devices");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(255);
            entity.Property(e => e.Name).HasDefaultValue("");
            entity.Property(e => e.ConfigType).IsRequired();
            entity.Property(e => e.ConfigType).HasMaxLength(10);
            entity.Property(e => e.DeviceType).IsRequired();
            entity.Property(e => e.DeviceType).HasMaxLength(100);
            entity.Property(e => e.DeviceType).HasDefaultValue("");
            entity.Property(e => e.Mac).IsRequired();
            entity.Property(e => e.Mac).HasMaxLength(32);
            entity.Property(e => e.Mac).HasDefaultValue("");
            entity.Property(e => e.Ip).IsRequired();
            entity.Property(e => e.Ip).HasMaxLength(64);
            entity.Property(e => e.Ip).HasDefaultValue("");
            entity.Property(e => e.Mask).IsRequired();
            entity.Property(e => e.Mask).HasMaxLength(64);
            entity.Property(e => e.Mask).HasDefaultValue("");
            entity.Property(e => e.Gateway).IsRequired();
            entity.Property(e => e.Gateway).HasMaxLength(64);
            entity.Property(e => e.Gateway).HasDefaultValue("");
            entity.Property(e => e.Block).HasDefaultValue(0);
            entity.Property(e => e.CreatedBy).HasMaxLength(100);
            entity.Property(e => e.UpdatedBy).HasMaxLength(100);
            entity.HasIndex(e => new { e.PkListUuid, e.Block }).IsUnique();
            var pkListUuid = entity.Property(x => x.PkListUuid)
                .HasColumnName("PKlistUUID")
                .HasMaxLength(36)
                .IsFixedLength()
                .IsRequired(false);

            if(isMySql)
                pkListUuid.UseCollation("utf8_general_ci");
            entity.HasOne(x => x.UuidRecord).WithMany().HasForeignKey(x => x.PkListUuid).OnDelete(DeleteBehavior.Restrict);
            entity.Property(x => x.PkListSid).HasColumnName("PKlistSID").HasColumnType("char(8)").HasMaxLength(8).IsFixedLength();
            entity.HasOne(x => x.SidRecord).WithMany().HasForeignKey(x => x.PkListSid).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DeviceParameterDescriptionEntity>(entity =>
        {
            entity.ToTable("DeviceParameterDescriptions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.Description)
                .HasColumnType(isMySql ? "text" : "TEXT")
                .IsRequired();
            entity.Property(x => x.Language)
                .HasMaxLength(10)
                .HasDefaultValue("РУ")
                .IsRequired();
        });

        modelBuilder.Entity<DeviceParameterEntity>(entity =>
        {
            entity.ToTable("DeviceParameters");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.Index).HasColumnName("ParameterIndex").IsRequired();
            entity.Property(x => x.ObjectType).HasMaxLength(32).HasDefaultValue("DEVICE").IsRequired();
            entity.Property(x => x.DataType).HasMaxLength(32).IsRequired();
            entity.Property(x => x.JsonName).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(255).IsRequired();
            entity.Property(x => x.ValueRange).HasMaxLength(512).HasDefaultValue("").IsRequired();
            entity.Property(x => x.DescriptionId).IsRequired();
            entity.Property(x => x.CanGet);
            entity.Property(x => x.CanSet);
            entity.Property(x => x.IsPresentDc96).HasColumnName("IsPresent_dc96").HasDefaultValue(false);
            entity.Property(x => x.IsPresentDim220).HasColumnName("IsPresent_dim220").HasDefaultValue(false);
            entity.Property(x => x.IsPresentIkb).HasColumnName("IsPresent_ikb").HasDefaultValue(false);
            entity.Property(x => x.IsPresentPixelgate).HasColumnName("IsPresent_pixelgate").HasDefaultValue(false);
            entity.Property(x => x.IsPresentMobigate).HasColumnName("IsPresent_mobigate").HasDefaultValue(false);
            entity.Property(x => x.IsPresentNetgate).HasColumnName("IsPresent_netgate").HasDefaultValue(false);
            entity.Property(x => x.IsPresentNetgate8).HasColumnName("IsPresent_netgate8").HasDefaultValue(false);
            entity.Property(x => x.IsPresentPictgate).HasColumnName("IsPresent_pictgate").HasDefaultValue(false);
            entity.Property(x => x.IsPresentPu24).HasColumnName("IsPresent_pu24").HasDefaultValue(false);
            entity.Property(x => x.IsPresentPu6).HasColumnName("IsPresent_pu6").HasDefaultValue(false);
            entity.HasIndex(x => new { x.ObjectType, x.Index }).IsUnique()
                .HasDatabaseName("IX_DeviceParameters_ObjectType_Index");
            entity.HasIndex(x => x.DescriptionId);
            entity.HasOne(x => x.Description)
                .WithMany()
                .HasForeignKey(x => x.DescriptionId)
                .HasConstraintName("FK_DP_DPD_DescriptionId")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TaypeDeviceEntity>(entity =>
        {
            entity.ToTable("taypeDevices");

            entity.HasKey(x => x.PkTaypeDevices);

            entity.Property(x => x.PkTaypeDevices)
                .HasColumnName("PKtaypeDevices")
                .ValueGeneratedOnAdd();

            entity.Property(x => x.Name)
                .HasColumnName("Name")
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(x => x.IdTxtDConTxtName)
                .HasColumnName("idtxtDCon_txt_name")
                .IsRequired();

            var brend = entity.Property(x => x.Brend)
                .HasColumnName("Brend")
                .HasDefaultValue("ADL");

            if(isMySql)
                brend.HasColumnType("enum('etc','ADL')");

            entity.Property(x => x.TypeCodeUnit)
                .HasColumnName("typeCodeUnit")
                .HasColumnType("char(2)")
                .HasMaxLength(2)
                .IsFixedLength()
                .IsRequired();

            entity.Property(x => x.IdTxtDConTxtNote)
                .HasColumnName("idtxtDCon_txt_note");

            entity.Property(x => x.RegWebUser)
                .HasColumnName("regWebUser")
                .HasMaxLength(50)
                .IsRequired();

            var dateRec = entity.Property(x => x.DateRec)
                .HasColumnName("DateRec");

            if(isMySql)
                dateRec.HasColumnType("datetime");
            else
                dateRec.HasColumnType("TEXT");

            var dateRecOn = entity.Property(x => x.DateRecOn)
                .HasColumnName("DateRecOn");

            if(isMySql)
                dateRecOn
                    .HasColumnType("timestamp")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP");
            else
                dateRecOn
                    .HasColumnType("TEXT")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

            dateRecOn.ValueGeneratedOnAddOrUpdate();
        });

        modelBuilder.Entity<DeviceMulticastAddressEntity>(entity =>
        {
            entity.ToTable("DeviceMulticastAddresses");

            entity.HasKey(x => x.DeviceId);

            entity.Property(x => x.MultiCastAddress)
                .HasMaxLength(15)
                .IsRequired();

            entity.HasIndex(x => x.MultiCastAddress)
                .IsUnique();

            entity.HasOne<DeviceEntity>()
                .WithOne()
                .HasForeignKey<DeviceMulticastAddressEntity>(x => x.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceMulticastSubscriptionEntity>(entity =>
        {
            entity.ToTable("DeviceMulticastSubscriptions");

            entity.HasKey(x => new { x.DeviceId, x.MulticastAddress });

            entity.Property(x => x.MulticastAddress)
                .HasMaxLength(15)
                .IsRequired();      

            entity.HasOne<DeviceEntity>()
                .WithMany()
                .HasForeignKey(x => x.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PuDeviceEntity>(entity =>
        {
            entity.ToTable("PuDevices");
            entity.HasKey(e => e.DeviceId);
            entity.Property(e => e.DeviceId).ValueGeneratedNever();
            entity.Property(e => e.Priority).HasDefaultValue(5);
            entity.Property(e => e.PictureSwitchTime).HasDefaultValue(0);
            entity.Property(e => e.PageCount).HasDefaultValue(1);
            entity.Property(e => e.SwapX).HasDefaultValue(0);
            entity.Property(e => e.SwapY).HasDefaultValue(0);
            entity.Property(e => e.Brightness).HasDefaultValue(100);
            entity.Property(e => e.BrightnessSleep).HasDefaultValue(100);
            entity.Property(e => e.SleepTimeout).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PuChannelEntity>(entity =>
        {
            entity.ToTable("PuChannels");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(255);
            entity.Property(e => e.Name).HasDefaultValue("");
            entity.Property(e => e.AdlpIndex).HasDefaultValue(0);
            entity.Property(e => e.Type).HasDefaultValue(1);
        });

        modelBuilder.Entity<PuDeviceChannelEntity>(entity =>
        {
            entity.ToTable("PuDeviceChannels");
            entity.HasKey(e => new { e.DeviceId, e.ChannelId });
            entity.Property(e => e.Position).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<PuChannelEntity>().WithMany().HasForeignKey(e => e.ChannelId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PuGroupEntity>(entity =>
        {
            entity.ToTable("PuGroups");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.AdlpIndex).HasDefaultValue(0);
        });

        modelBuilder.Entity<PuDeviceGroupEntity>(entity =>
        {
            entity.ToTable("PuDeviceGroups");
            entity.HasKey(e => new { e.DeviceId, e.GroupId });
            entity.Property(e => e.Position).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<PuGroupEntity>().WithMany().HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PuGroupChannelEntity>(entity =>
        {
            entity.ToTable("PuGroupChannels");
            entity.HasKey(e => new { e.GroupId, e.Slot });
            entity.HasOne<PuGroupEntity>().WithMany().HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PuPictureEntity>(entity =>
        {
            entity.ToTable("PuPictures");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(255);
            entity.Property(e => e.Name).HasDefaultValue("");
        });

        modelBuilder.Entity<PuDevicePictureEntity>(entity =>
        {
            entity.ToTable("PuDevicePictures");
            entity.HasKey(e => new { e.DeviceId, e.PictureId });
            entity.Property(e => e.Position).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<PuPictureEntity>().WithMany().HasForeignKey(e => e.PictureId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PuButtonEntity>(entity =>
        {
            entity.ToTable("PuButtons");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Page).HasDefaultValue(1);
            entity.Property(e => e.LocalChannel).HasDefaultValue(0);
            entity.Property(e => e.PosX).HasDefaultValue(0);
            entity.Property(e => e.PosY).HasDefaultValue(0);
            entity.Property(e => e.Icon).HasDefaultValue(0);
            entity.Property(e => e.Color).HasDefaultValue(0);
        });

        modelBuilder.Entity<PuDeviceButtonEntity>(entity =>
        {
            entity.ToTable("PuDeviceButtons");
            entity.HasKey(e => new { e.DeviceId, e.ButtonId });
            entity.Property(e => e.Position).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<PuButtonEntity>().WithMany().HasForeignKey(e => e.ButtonId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PuButtonChannelEntity>(entity =>
        {
            entity.ToTable("PuButtonChannels");
            entity.HasKey(e => new { e.DeviceId, e.ButtonId });
            entity.HasOne<PuDeviceButtonEntity>().WithMany().HasForeignKey(e => new { e.DeviceId, e.ButtonId }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExecDeviceEntity>(entity =>
        {
            entity.ToTable("ExecDevices");
            entity.HasKey(e => e.DeviceId);
            entity.Property(e => e.DeviceId).ValueGeneratedNever();
            entity.Property(e => e.BaseChannel).IsRequired();
            entity.Property(e => e.BaseChannel).HasMaxLength(255);
            entity.Property(e => e.BaseChannel).HasDefaultValue("");
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExecStreamEntity>(entity =>
        {
            entity.ToTable("ExecStreams");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Protocol).IsRequired();
            entity.Property(e => e.Protocol).HasMaxLength(50);
            entity.Property(e => e.Protocol).HasDefaultValue("нет");
            entity.Property(e => e.Universe).HasDefaultValue(0);
            entity.Property(e => e.Address).HasDefaultValue(1);
        });

        modelBuilder.Entity<ExecDeviceStreamEntity>(entity =>
        {
            entity.ToTable("ExecDeviceStreams");
            entity.HasKey(e => new { e.DeviceId, e.StreamId });
            entity.Property(e => e.Position).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ExecStreamEntity>().WithMany().HasForeignKey(e => e.StreamId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExecChannelEntity>(entity =>
        {
            entity.ToTable("ExecChannels");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.GlobalIndex).HasDefaultValue(0);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(255);
            entity.Property(e => e.Name).HasDefaultValue("");
            entity.Property(e => e.Control).IsRequired();
            entity.Property(e => e.Control).HasMaxLength(20);
            entity.Property(e => e.Control).HasDefaultValue("adlp");
            entity.Property(e => e.Wide).HasDefaultValue(false);
            entity.Property(e => e.Patch).HasDefaultValue(0);
            entity.Property(e => e.Preheat).HasDefaultValue(0);
            entity.Property(e => e.LimitValue).HasDefaultValue(100);
            entity.Property(e => e.Curve).HasDefaultValue(0);
            entity.Property(e => e.SwitchDelay).HasDefaultValue(0);
        });

        modelBuilder.Entity<ExecDeviceChannelEntity>(entity =>
        {
            entity.ToTable("ExecDeviceChannels");
            entity.HasKey(e => new { e.DeviceId, e.ChannelId });
            entity.Property(e => e.Position).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ExecChannelEntity>().WithMany().HasForeignKey(e => e.ChannelId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExecChannelStreamEntity>(entity =>
        {
            entity.ToTable("ExecChannelStreams");
            entity.HasKey(e => new { e.DeviceId, e.ChannelId });
            entity.HasOne<ExecDeviceChannelEntity>().WithMany().HasForeignKey(e => new { e.DeviceId, e.ChannelId }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditContextEntity>(entity =>
        {
            entity.ToTable("_audit_context");
            entity.HasKey(e => e.Key);
            entity.Property(e => e.Key).ValueGeneratedNever();
            entity.Property(e => e.Key).HasColumnName("key");
            entity.Property(e => e.Key).IsRequired();
            entity.Property(e => e.Key).HasMaxLength(255);
            entity.Property(e => e.Value).HasColumnName("value");
            entity.Property(e => e.Value).IsRequired();
            entity.Property(e => e.Value).HasMaxLength(255);
        });

        modelBuilder.Entity<NetGateDeviceEntity>(entity =>
        {
            entity.ToTable("NetGateDevices");
            entity.HasKey(e => e.DeviceId);
            entity.Property(e => e.DeviceId).ValueGeneratedNever();
            entity.Property(e => e.ConveyorCount).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NetGateConveyorEntity>(entity =>
        {
            entity.ToTable("NetGateConveyors");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.SourceAProtocol).IsRequired();
            entity.Property(e => e.SourceAProtocol).HasMaxLength(50);
            entity.Property(e => e.SourceAProtocol).HasDefaultValue("нет");
            entity.Property(e => e.SourceAUniverse).HasDefaultValue(0);
            entity.Property(e => e.SourceBProtocol).IsRequired();
            entity.Property(e => e.SourceBProtocol).HasMaxLength(50);
            entity.Property(e => e.SourceBProtocol).HasDefaultValue("нет");
            entity.Property(e => e.SourceBUniverse).HasDefaultValue(0);
            entity.Property(e => e.SourceCProtocol).IsRequired();
            entity.Property(e => e.SourceCProtocol).HasMaxLength(50);
            entity.Property(e => e.SourceCProtocol).HasDefaultValue("нет");
            entity.Property(e => e.SourceCUniverse).HasDefaultValue(0);
            entity.Property(e => e.DestinationProtocol).IsRequired();
            entity.Property(e => e.DestinationProtocol).HasMaxLength(50);
            entity.Property(e => e.DestinationProtocol).HasDefaultValue("нет");
            entity.Property(e => e.DestinationUniverse).HasDefaultValue(0);
            entity.Property(e => e.SourceSelect).HasDefaultValue(0);
            entity.Property(e => e.SumType).HasDefaultValue(0);
            entity.Property(e => e.Frequency).HasDefaultValue(0);
            entity.Property(e => e.Recordable).HasDefaultValue(false);
            entity.Property(e => e.Timeouted).HasDefaultValue(false);
            entity.Property(e => e.RdmEnabled).HasDefaultValue(false);
            entity.Property(e => e.SumBFrom).HasDefaultValue(0);
            entity.Property(e => e.SumBTo).HasDefaultValue(255);
            entity.Property(e => e.SumCFrom).HasDefaultValue(256);
            entity.Property(e => e.SumCTo).HasDefaultValue(511);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NetGateChannelEntity>(entity =>
        {
            entity.ToTable("NetGateChannels");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(255);
            entity.Property(e => e.Name).HasDefaultValue("");
            entity.Property(e => e.AdlpIndex).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NetGatePictureEntity>(entity =>
        {
            entity.ToTable("NetGatePictures");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Picture).HasDefaultValue(0);
            entity.Property(e => e.FadeIn).HasDefaultValue(0);
            entity.Property(e => e.FadeOut).HasDefaultValue(0);
            entity.Property(e => e.Mux1).HasDefaultValue(0);
            entity.Property(e => e.Mux2).HasDefaultValue(0);
            entity.Property(e => e.Mux3).HasDefaultValue(0);
            entity.Property(e => e.Mux4).HasDefaultValue(0);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceGroupEntity>(entity =>
        {
            entity.ToTable("DeviceGroups");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(255);
            entity.Property(e => e.Name).HasDefaultValue("");
            entity.Property(e => e.CreatedBy).HasMaxLength(100);
            entity.Property(e => e.UpdatedBy).HasMaxLength(100);
        });

        modelBuilder.Entity<DeviceGroupDeviceEntity>(entity =>
        {
            entity.ToTable("DeviceGroupDevices");
            entity.HasKey(e => new { e.GroupId, e.DeviceId });
            entity.HasIndex(e => e.DeviceId)
                .IsUnique()
                .HasDatabaseName("UX_DeviceGroupDevices_DeviceId");
            entity.Property(e => e.Position).HasDefaultValue(0);
            entity.HasOne<DeviceGroupEntity>().WithMany().HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MacAddressRangeEntity>(entity =>
        {
            entity.ToTable("MacAddressRanges");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.AssignmentType).HasMaxLength(16).IsRequired();
            entity.Property(x => x.Prefix).HasMaxLength(17).IsRequired();
            entity.Property(x => x.StartAddress).IsRequired();
            entity.Property(x => x.EndAddress).IsRequired();
            entity.Property(x => x.IsEnabled).HasDefaultValue(true);
            entity.Property(x => x.Description).HasMaxLength(255).HasDefaultValue("").IsRequired();
            entity.HasIndex(x => x.IsEnabled).HasDatabaseName("IX_MacAddressRanges_IsEnabled");
        });
    }
}
