#nullable enable
using AdlpLib.Core;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Persistence;
using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AdlpLib.Configuration.Application
{
    /// <summary>
    /// Строка представлений ListExecChannelsMulticastShot / ListPuChannelsMulticastShot
    /// (индекс канала ADLP и мультикаст-адрес устройства).
    /// </summary>
    internal sealed class MulticastViewRow
    {
        public int ChannelIndex { get; set; }
        public string Address { get; set; } = string.Empty;
    }

    /// <summary>Краткие сведения об устройстве для отображения в списке.</summary>
    public class DeviceHeader
    {
        public long Id { get; set; }
        public string ConfigType { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public string Mac { get; set; } = string.Empty;
        public string Ip { get; set; } = string.Empty;
        public string Mask { get; set; } = string.Empty;
        public string Gateway { get; set; } = string.Empty;
        public int Block { get; set; }

        public override string ToString() => $"[{ConfigType}] {Name} [{Mac}]";
    }

    /// <summary>
    /// Репозиторий конфигураций, использующий EF Core для CRUD-операций.
    /// SQLite/MySQL выбирается через AdlpDbContextFactory. Прямой SQL оставлен
    /// только для DDL триггеров аудита и явного удаления схемы.
    /// </summary>
    public sealed class DeviceConfigRepository
    {
        private const string TypePu6 = "PU6";
        private const string TypePuBW = "PUBW";
        private const string TypePu = "PU";
        private const string TypeExec = "EXEC";
        private const string TypeIkb = "IKB";
        private const string TypeDimmer220 = "DIM220";
        private const string TypeDimmerCabinet = "DIMCABINET";
        private const string TypeNetGate = "NETGATE";
        private const string TypeIndiGate = "INDIGATE";
        private const string TypeMobiGate = "MOBIGATE";
        private const string TypeNetGate8 = "NETGATE8";
        private const string TypePictGate = "PICTGATE";

        private readonly string _connectionString;
        private readonly DatabaseType _dbType;

        public DeviceConfigRepository(string connectionString, DatabaseType dbType)
        {
            _connectionString = connectionString;
            _dbType = dbType;
        }

        private AdlpDbContext CreateDbContext() =>
            AdlpDbContextFactory.Create(_connectionString, _dbType);

        // ---------------------------------------------------------------------
        // Инициализация схемы. Структура таблиц управляется миграциями EF Core.
        // ---------------------------------------------------------------------

        public async Task EnsureSchemaAsync(CancellationToken ct = default)
        {
            await using var db = CreateDbContext();
            try
            {
                await AdlpDatabaseInitializer.ApplyPendingMigrationsAsync(db, ct)
                    .ConfigureAwait(false);
            }
            catch(Exception ex)
            {
                string diagnostics = await GetDatabaseDiagnosticsAsync(
                    CancellationToken.None);

                throw new InvalidOperationException(
                    ex.GetBaseException().Message +
                    Environment.NewLine +
                    Environment.NewLine +
                    diagnostics,
                    ex);
            }


            await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
            try
            {
                await EnsureAuditTriggersAsync(db.Database.GetDbConnection(), ct).ConfigureAwait(false);
            }
            finally
            {
                await db.Database.CloseConnectionAsync().ConfigureAwait(false);
            }

            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Оставляем триггеры аудита в БД: EF Core не имеет переносимого API
        /// для создания триггеров, зато все обычные операции ниже выполняются через EF.
        /// </summary>
        private async Task EnsureAuditTriggersAsync(DbConnection conn, CancellationToken ct)
        {
            if(_dbType == DatabaseType.MySQL)
            {
                await ExecuteDdlAsync(conn, "DROP TRIGGER IF EXISTS trg_devices_bi;", ct).ConfigureAwait(false);
                await ExecuteDdlAsync(conn, @"
                    CREATE TRIGGER trg_devices_bi
                    BEFORE INSERT ON Devices
                    FOR EACH ROW
                    BEGIN
                        SET NEW.CreatedAt = UTC_TIMESTAMP();
                        SET NEW.UpdatedAt = UTC_TIMESTAMP();
                        SET NEW.CreatedBy = COALESCE(@app_user, USER());
                        SET NEW.UpdatedBy = COALESCE(@app_user, USER());
                    END;", ct).ConfigureAwait(false);

                await ExecuteDdlAsync(conn, "DROP TRIGGER IF EXISTS trg_devices_bu;", ct).ConfigureAwait(false);
                await ExecuteDdlAsync(conn, @"
                    CREATE TRIGGER trg_devices_bu
                    BEFORE UPDATE ON Devices
                    FOR EACH ROW
                    BEGIN
                        SET NEW.UpdatedAt = UTC_TIMESTAMP();
                        SET NEW.UpdatedBy = COALESCE(@app_user, USER());
                        SET NEW.CreatedAt = OLD.CreatedAt;
                        SET NEW.CreatedBy = OLD.CreatedBy;
                    END;", ct).ConfigureAwait(false);
            }
            else
            {
                await ExecuteDdlAsync(conn, "DROP TRIGGER IF EXISTS trg_devices_ai;", ct).ConfigureAwait(false);
                await ExecuteDdlAsync(conn, @"
                    CREATE TRIGGER trg_devices_ai
                    AFTER INSERT ON Devices
                    FOR EACH ROW
                    BEGIN
                        UPDATE Devices
                           SET CreatedAt = datetime('now'),
                               UpdatedAt = datetime('now'),
                               CreatedBy = COALESCE((SELECT value FROM _audit_context WHERE key = 'user'), ''),
                               UpdatedBy = COALESCE((SELECT value FROM _audit_context WHERE key = 'user'), '')
                         WHERE Id = NEW.Id;
                    END;", ct).ConfigureAwait(false);

                await ExecuteDdlAsync(conn, "DROP TRIGGER IF EXISTS trg_devices_au;", ct).ConfigureAwait(false);
                await ExecuteDdlAsync(conn, @"
                    CREATE TRIGGER trg_devices_au
                    AFTER UPDATE ON Devices
                    FOR EACH ROW
                    WHEN NEW.UpdatedAt IS OLD.UpdatedAt
                    BEGIN
                        UPDATE Devices
                           SET UpdatedAt = datetime('now'),
                               UpdatedBy = COALESCE((SELECT value FROM _audit_context WHERE key = 'user'), '')
                         WHERE Id = NEW.Id;
                    END;", ct).ConfigureAwait(false);
            }
        }

        private static async Task ExecuteDdlAsync(DbConnection conn, string sql, CancellationToken ct)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Открывает соединение на время операции и задаёт имя пользователя для старых
        /// audit-триггеров. При открытом соединении EF не переключает сессию посреди операции.
        /// </summary>
        private async Task PrepareConnectionAsync(AdlpDbContext db, CancellationToken ct)
        {
            await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
            string userName = GetDatabaseAuditUser();

            if(_dbType == DatabaseType.SQLite)
            {
                var row = await db.AuditContext
                    .SingleOrDefaultAsync(x => x.Key == "user", ct)
                    .ConfigureAwait(false);

                if(row == null)
                    db.AuditContext.Add(new AuditContextEntity { Key = "user", Value = userName });
                else
                    row.Value = userName;

                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            else
            {
                await db.Database.ExecuteSqlRawAsync("SET @app_user = {0};", new object[] { userName }, ct).ConfigureAwait(false);

                await db.Database.ExecuteSqlRawAsync("SET @BDConfigADLDCon_regWebUser = {0};", new object[] { userName }, ct).ConfigureAwait(false);
            }
        }

        // ---------------------------------------------------------------------
        // Сохранение
        // ---------------------------------------------------------------------

        public async Task<long> SaveAsync(DeviceConfigDtoBase dto, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(dto);

            await using var db = CreateDbContext();
            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);
            await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            try
            {
                string configType = ConfigTypeOf(dto);

                // Выбранные SID и listUUID должны существовать и соответствовать друг другу и типу устройства.
                if(_dbType == DatabaseType.MySQL)
                    await ValidateListUuidAsync(db, dto, configType, ct).ConfigureAwait(false);

                DeviceEntity device;

                if(dto.Id == 0)
                {
                    device = null;

                    if(!string.IsNullOrWhiteSpace(dto.PkListUuid))
                    {
                        device = await db.Devices
                            .SingleOrDefaultAsync(
                                x => x.PkListUuid == dto.PkListUuid &&
                                     x.Block == dto.Block,
                                ct);
                    }

                    if(device == null)
                    {
                        device = new DeviceEntity();
                        db.Devices.Add(device);
                    }
                }
                else
                {
                    device = await db.Devices
                        .SingleOrDefaultAsync(x => x.Id == dto.Id, ct)
                        .ConfigureAwait(false)
                        ?? throw new InvalidOperationException($"Устройство с Id={dto.Id} не найдено.");
                }

                CopyToEntity(dto, device, configType);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                long deviceId = device.Id;

                await DeleteDependentsAsync(db, deviceId, ct).ConfigureAwait(false);

                switch(dto)
                {
                    case PuConfigDtoBase pu:
                        await SavePuDependentsAsync(db, deviceId, pu, ct).ConfigureAwait(false);
                        break;
                    case ExecConfigDto exec:
                        await SaveExecDependentsAsync(db, deviceId, exec, ct).ConfigureAwait(false);
                        break;
                    case NetGateConfigDto netGate:
                        await SaveNetGateDependentsAsync(db, deviceId, netGate, ct).ConfigureAwait(false);
                        break;
                    default:
                        throw new NotSupportedException($"Тип {dto.GetType().Name} не поддержан.");
                }

                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                await tx.CommitAsync(ct).ConfigureAwait(false);
                dto.Id = deviceId;
                return deviceId;
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        private static void CopyToEntity(DeviceConfigDtoBase dto, DeviceEntity entity, string configType)
        {
            entity.Name = dto.Name ?? string.Empty;
            entity.PkListUuid = string.IsNullOrWhiteSpace(dto.PkListUuid) ? null : dto.PkListUuid.Trim();
            entity.ConfigType = configType;
            entity.DeviceType = dto.DeviceType ?? string.Empty;
            entity.PkListSid = string.IsNullOrWhiteSpace(dto.PkListSid) ? null : dto.PkListSid.Trim();
            entity.Mac = dto.Mac ?? string.Empty;
            entity.Ip = dto.Ip ?? string.Empty;
            entity.Mask = dto.Mask ?? string.Empty;
            entity.Gateway = dto.Gateway ?? string.Empty;
            entity.Block = dto.Block;
        }

        // ---------------------------------------------------------------------
        // listUUID: связка SID + физическое устройство (SN) + тип устройства
        // ---------------------------------------------------------------------

        /// <summary>listUUID существует только в MySQL-схеме.</summary>
        public bool SupportsListUuid => _dbType == DatabaseType.MySQL;

        /// <summary>Записи listUUID для данного SID и типа устройства (для выпадающего списка).</summary>
        public async Task<List<ListUuidEntity>> GetListUuidsAsync(string sid, string configType, CancellationToken ct = default)
        {
            if(!SupportsListUuid || string.IsNullOrWhiteSpace(sid))
                return new List<ListUuidEntity>();

            await using var db = CreateDbContext();

            int typeId = await TryResolveTypeDeviceIdAsync(db, configType, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"Для типа '{configType}' нет соответствия в taypeDevices.");

            string key = sid.Trim();

            return await db.ListUuids.AsNoTracking()
                .Where(x => x.FkListSid == key && x.FkTypeDevices == typeId)
                .OrderBy(x => x.NumBlock)
                .ToListAsync(ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Создаёт запись listUUID для пары SID, серийного номера и типа устройства.
        /// UUID, номер блока, порт и аудит-поля формируются приложением, а не триггерами MySQL.
        /// </summary>
        public async Task<ListUuidEntity> CreateListUuidAsync(
            string sid,
            string configType,
            string sn,
            CancellationToken ct = default)
        {
            if(!SupportsListUuid)
                throw new NotSupportedException("Создание UUID поддерживается только в MySQL.");

            sid = sid?.Trim().ToUpperInvariant() ?? string.Empty;
            sn = sn?.Trim().ToUpperInvariant() ?? string.Empty;

            if(sid.Length != 8 || !sid.All(Uri.IsHexDigit))
                throw new ArgumentException("SID должен состоять из 8 шестнадцатеричных символов.", nameof(sid));

            if(sn.Length == 0 || sn.Length > 32)
                throw new ArgumentException("SN должен содержать от 1 до 32 символов.", nameof(sn));

            await using var db = CreateDbContext();
            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);

            // GET_LOCK сериализует распределение NumBlock и port даже при нескольких
            // одновременно работающих экземплярах ADL.Server.
            await AcquireListUuidAllocationLockAsync(db, ct).ConfigureAwait(false);
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                try
                {
                    int typeId = await TryResolveTypeDeviceIdAsync(db, configType, ct).ConfigureAwait(false)
                        ?? throw new InvalidOperationException(
                            $"Для типа '{configType}' нет соответствия в taypeDevices.");

                    if(!await db.ListSids.AnyAsync(x => x.PkListSid == sid, ct).ConfigureAwait(false))
                        throw new InvalidOperationException($"SID '{sid}' отсутствует в listSID.");

                    if(await FindListUuidCoreAsync(db, sid, sn, typeId, ct).ConfigureAwait(false) != null)
                        throw new InvalidOperationException(
                            $"Запись с SN '{sn}' для этого SID и типа устройства уже существует.");

                    string uuid = DeviceIdentityGenerator.GenerateUuid(sn, typeId);

                    var uuidCollision = await db.ListUuids.AsNoTracking()
                        .SingleOrDefaultAsync(x => x.PkListUuid == uuid, ct)
                        .ConfigureAwait(false);

                    if(uuidCollision != null)
                        throw new InvalidOperationException(
                            $"UUID '{uuid}' уже зарегистрирован для другого SID или SN. " +
                            "Проверьте справочник listUUID.");

                    int nextBlock = await GetNextBlockAsync(db, sid, typeId, ct).ConfigureAwait(false);
                    int nextPort = await GetNextDevicePortAsync(db, sn, ct).ConfigureAwait(false);
                    DateTime now = DateTime.UtcNow;

                    var entity = new ListUuidEntity
                    {
                        PkListUuid = uuid,
                        Sn = sn,
                        FkListSid = sid,
                        FkTypeDevices = typeId,
                        NumBlock = nextBlock,
                        IdTxtDCon = 10000,
                        Port = nextPort,
                        RegWebUser = GetDatabaseAuditUser(),
                        DateRec = now
                    };

                    db.ListUuids.Add(entity);
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    await tx.CommitAsync(ct).ConfigureAwait(false);

                    return await db.ListUuids.AsNoTracking()
                        .SingleAsync(x => x.PkListUuid == uuid, ct)
                        .ConfigureAwait(false);
                }
                catch
                {
                    await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
            }
            finally
            {
                await ReleaseListUuidAllocationLockAsync(db).ConfigureAwait(false);
            }
        }

        public async Task<bool> ListSidExistsAsync(string sid, CancellationToken ct = default)
        {
            sid = sid?.Trim() ?? string.Empty;
            if(sid.Length == 0)
                return false;

            await using var db = CreateDbContext();
            return await db.ListSids.AsNoTracking()
                .AnyAsync(x => x.PkListSid == sid, ct).ConfigureAwait(false);
        }

        /// <summary>Запись listUUID по ключу или null, если её нет (или нет поддержки listUUID).</summary>
        public async Task<ListUuidEntity?> FindListUuidAsync(string pkListUuid, CancellationToken ct = default)
        {
            pkListUuid = pkListUuid?.Trim() ?? string.Empty;
            if(!SupportsListUuid || pkListUuid.Length == 0)
                return null;

            await using var db = CreateDbContext();
            return await db.ListUuids.AsNoTracking()
                .FirstOrDefaultAsync(x => x.PkListUuid == pkListUuid, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Регистрирует SID и UUID, считанные с физического устройства.
        /// Переданные устройством идентификаторы сохраняются без повторной генерации.
        /// Номер блока, порт и аудит-поля рассчитываются приложением.
        /// </summary>
        /// <returns>(SID добавлен, UUID добавлен)</returns>
        public async Task<(bool SidCreated, bool UuidCreated)> RegisterDeviceIdentityAsync(
            string sid,
            string? pkListUuid,
            string configType,
            string sidName,
            string sn,
            string comment,
            CancellationToken ct = default)
        {
            if(!SupportsListUuid)
                throw new NotSupportedException("Добавление SID и UUID поддерживается только в MySQL.");

            sid = sid?.Trim().ToUpperInvariant() ?? string.Empty;
            pkListUuid = string.IsNullOrWhiteSpace(pkListUuid) ? null : pkListUuid.Trim().ToUpperInvariant();
            sidName = sidName?.Trim() ?? string.Empty;
            sn = sn?.Trim().ToUpperInvariant() ?? string.Empty;
            comment ??= string.Empty;

            if(sid.Length != 8 || !sid.All(Uri.IsHexDigit))
                throw new ArgumentException("SID должен состоять из 8 шестнадцатеричных символов.", nameof(sid));

            if(sidName.Length == 0 || sidName.Length > 64)
                throw new ArgumentException("Название SID должно быть от 1 до 64 символов.", nameof(sidName));

            if(comment.Length > 255)
                comment = comment[..255];

            string? normalizedUuid = null;
            if(pkListUuid != null)
            {
                if(!Guid.TryParse(pkListUuid, out Guid parsedUuid) || parsedUuid == Guid.Empty)
                    throw new ArgumentException("UUID устройства имеет неверный формат.", nameof(pkListUuid));

                normalizedUuid = parsedUuid.ToString("D").ToUpperInvariant();

                if(sn.Length == 0 || sn.Length > 32)
                    throw new ArgumentException("SN должен содержать от 1 до 32 символов.", nameof(sn));
            }

            await using var db = CreateDbContext();
            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);

            await AcquireListUuidAllocationLockAsync(db, ct).ConfigureAwait(false);
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                try
                {
                    DateTime now = DateTime.UtcNow;
                    string auditUser = GetDatabaseAuditUser();

                    bool sidCreated = false;
                    if(!await db.ListSids.AnyAsync(x => x.PkListSid == sid, ct).ConfigureAwait(false))
                    {
                        db.ListSids.Add(new ListSidEntity
                        {
                            PkListSid = sid,
                            NameObjSid = sidName,
                            IdTxtDCon = 10000,
                            Comment = comment,
                            RegWebUser = auditUser,
                            DateRec = now
                        });

                        sidCreated = true;
                    }

                    bool uuidCreated = false;
                    if(normalizedUuid != null)
                    {
                        int typeId = await TryResolveTypeDeviceIdAsync(db, configType, ct).ConfigureAwait(false)
                            ?? throw new InvalidOperationException(
                                $"Для типа '{configType}' нет соответствия в taypeDevices.");

                        var existingUuid = await db.ListUuids.AsNoTracking()
                            .SingleOrDefaultAsync(x => x.PkListUuid == normalizedUuid, ct)
                            .ConfigureAwait(false);

                        if(existingUuid != null)
                        {
                            bool sameIdentity =
                                string.Equals(existingUuid.FkListSid.Trim(), sid, StringComparison.OrdinalIgnoreCase) &&
                                existingUuid.FkTypeDevices == typeId &&
                                string.Equals(existingUuid.Sn?.Trim(), sn, StringComparison.OrdinalIgnoreCase);

                            if(!sameIdentity)
                                throw new InvalidOperationException(
                                    $"UUID '{normalizedUuid}' уже зарегистрирован с другими SID, SN или типом устройства.");
                        }
                        else
                        {
                            if(await FindListUuidCoreAsync(db, sid, sn, typeId, ct).ConfigureAwait(false) != null)
                                throw new InvalidOperationException(
                                    $"Для SID {sid} и этого типа уже есть запись с SN '{sn}' и другим UUID.");

                            int nextBlock = await GetNextBlockAsync(db, sid, typeId, ct).ConfigureAwait(false);
                            int nextPort = await GetNextDevicePortAsync(db, sn, ct).ConfigureAwait(false);

                            db.ListUuids.Add(new ListUuidEntity
                            {
                                PkListUuid = normalizedUuid,
                                Sn = sn,
                                FkListSid = sid,
                                FkTypeDevices = typeId,
                                NumBlock = nextBlock,
                                IdTxtDCon = 10000,
                                Port = nextPort,
                                RegWebUser = auditUser,
                                DateRec = now
                            });

                            uuidCreated = true;
                        }
                    }

                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    await tx.CommitAsync(ct).ConfigureAwait(false);
                    return (sidCreated, uuidCreated);
                }
                catch
                {
                    await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
            }
            finally
            {
                await ReleaseListUuidAllocationLockAsync(db).ConfigureAwait(false);
            }
        }

        // ConfigType -> taypeDevices.Name. typeCodeUnit для этого не годится:
        // это числовой код семейства (char(2)), и он не уникален (PU24 и PU24C = "02").
        private static readonly Dictionary<string, string> TaypeDeviceNameByConfigType =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [TypeIkb] = "IKB24",
                [TypePuBW] = "PU24",
                [TypePu] = "PU24C",
                [TypePu6] = "PU6",
                [TypeDimmer220] = "DIM220",
                [TypeDimmerCabinet] = "DC96",
                [TypeNetGate] = "NET GATE",
                [TypeIndiGate] = "INDIGATE",
                [TypeMobiGate] = "MOBIGATE",
                [TypeNetGate8] = "NETGATE8",
                [TypePictGate] = "PICTGATE"
            };

        private static async Task<int?> TryResolveTypeDeviceIdAsync(AdlpDbContext db, string configType, CancellationToken ct)
        {
            if(!TaypeDeviceNameByConfigType.TryGetValue(configType.Trim(), out var name))
                return null;

            var ids = await db.TaypeDevices.AsNoTracking()
                .Where(x => x.Name == name)
                .Select(x => (int?)x.PkTaypeDevices)
                .Take(2)
                .ToListAsync(ct).ConfigureAwait(false);

            if(ids.Count > 1)
                throw new InvalidOperationException(
                    $"В taypeDevices несколько записей с Name '{name}'.");

            return ids.Count == 1 ? ids[0] : null;
        }

        private static async Task<string?> FindListUuidCoreAsync(
    AdlpDbContext db,
    string sid,
    string sn,
    int typeId,
    CancellationToken ct)
        {
            var keys = await db.ListUuids
                .AsNoTracking()
                .Where(x => x.FkListSid == sid &&
                            x.FkTypeDevices == typeId &&
                            x.Sn == sn)
                .Select(x => x.PkListUuid)
                .Take(2)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            if(keys.Count > 1)
                throw new InvalidOperationException(
                    $"В listUUID несколько записей для SID {sid}, SN '{sn}', типа {typeId}.");

            return keys.Count == 1
                ? keys[0].ToString().ToUpperInvariant()
                : null;
        }

        /// <summary>
        /// Блокирует создание записей listUUID на уровне MySQL-сессии.
        /// Глобальная блокировка нужна для атомарного распределения номера блока и порта.
        /// </summary>
        private const string ListUuidAllocationLockName = "ADL_LISTUUID_ALLOCATION_V1";

        private const int FirstDevicePort = 20000;

        // The old SQL function is unavailable. 20000 and descending allocation
        // are confirmed by the old trigger comment; 1024 is the new implementation's
        // non-privileged lower bound.
        private const int MinimumDevicePort = 1024;

        private static async Task AcquireListUuidAllocationLockAsync(
            AdlpDbContext db,
            CancellationToken ct)
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT GET_LOCK(@lockName, 30);";

            var parameter = command.CreateParameter();
            parameter.ParameterName = "@lockName";
            parameter.Value = ListUuidAllocationLockName;
            command.Parameters.Add(parameter);

            object? result = await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
            if(result == null || result == DBNull.Value || Convert.ToInt32(result) != 1)
                throw new TimeoutException(
                    "Не удалось получить блокировку распределения идентификаторов listUUID за 30 секунд.");
        }

        /// <summary>Освобождает глобальную блокировку распределения listUUID.</summary>
        private static async Task ReleaseListUuidAllocationLockAsync(AdlpDbContext db)
        {
            try
            {
                await using var command = db.Database.GetDbConnection().CreateCommand();
                command.CommandText = "SELECT RELEASE_LOCK(@lockName);";

                var parameter = command.CreateParameter();
                parameter.ParameterName = "@lockName";
                parameter.Value = ListUuidAllocationLockName;
                command.Parameters.Add(parameter);

                await command.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // При закрытии соединения MySQL автоматически освобождает принадлежащую ему блокировку.
            }
        }

        /// <summary>Возвращает следующий номер блока для SID и типа устройства.</summary>
        private static async Task<int> GetNextBlockAsync(
            AdlpDbContext db,
            string sid,
            int typeId,
            CancellationToken ct)
        {
            int? maxBlock = await db.ListUuids.AsNoTracking()
                .Where(x => x.FkListSid == sid && x.FkTypeDevices == typeId)
                .MaxAsync(x => (int?)x.NumBlock, ct)
                .ConfigureAwait(false);

            return (maxBlock ?? 0) + 1;
        }

        /// <summary>
        /// Выбирает первый свободный порт для SN: начинает с 20000 и движется вниз.
        /// Нижняя граница 1024 — правило новой реализации, а не восстановленная часть
        /// недоступной старой SQL-функции. Освободившиеся порты используются повторно.
        /// </summary>
        private static async Task<int> GetNextDevicePortAsync(
            AdlpDbContext db,
            string sn,
            CancellationToken ct)
        {
            var usedPorts = await db.ListUuids.AsNoTracking()
                .Where(x => x.Sn == sn && x.Port.HasValue)
                .Select(x => x.Port.Value)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            var used = usedPorts.ToHashSet();

            for(int port = FirstDevicePort; port >= MinimumDevicePort; port--)
            {
                if(!used.Contains(port))
                    return port;
            }

            throw new InvalidOperationException(
                $"Для физического устройства SN '{sn}' закончились свободные порты в диапазоне {MinimumDevicePort}–{FirstDevicePort}.");
        }

        /// <summary>Имя ОС-пользователя, используемое в аудит-полях старой схемы ADL.</summary>
        private static string GetDatabaseAuditUser()
        {
            string userName = Environment.UserName.Trim();
            return userName.Length <= 50 ? userName : userName[..50];
        }

        /// <summary>
        /// Проверяет перед сохранением: SID и listUUID выбраны, listUUID существует, относится к тому же SID
        /// и к тому же типу устройства. Devices.PKlistSID и PKlistUUID в БД NOT NULL.
        /// </summary>
        private async Task ValidateListUuidAsync(
            AdlpDbContext db, DeviceConfigDtoBase dto, string configType, CancellationToken ct)
        {
            string? sid = dto.PkListSid?.Trim();
            if(string.IsNullOrEmpty(sid))
                throw new InvalidOperationException("Не назначен SID устройства.");

            string? key = dto.PkListUuid?.Trim();
            if(string.IsNullOrEmpty(key))
                throw new InvalidOperationException("Не выбран UUID устройства (listUUID).");

            var row = await db.ListUuids.AsNoTracking()
                .SingleOrDefaultAsync(x => x.PkListUuid == key, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"UUID '{key}' отсутствует в listUUID.");

            if(!string.Equals(row.FkListSid.Trim(), sid, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"SID устройства ({sid}) не совпадает с SID записи listUUID ({row.FkListSid.Trim()}). " +
                    "Выберите UUID, созданный для этого SID.");

            int typeId = await TryResolveTypeDeviceIdAsync(db, configType, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"Для типа '{configType}' нет соответствия в taypeDevices.");

            if(row.FkTypeDevices != typeId)
                throw new InvalidOperationException(
                    "Тип устройства не совпадает с типом записи listUUID.");
        }

        public async Task<List<TaypeDeviceEntity>> GetTaypeDevicesAsync(CancellationToken ct = default)
        {
            await using var db = CreateDbContext();

            return await db.TaypeDevices
                .AsNoTracking()
                .OrderBy(x => x.Name)
                .ToListAsync(ct);
        }

        private static async Task SavePuDependentsAsync(
            AdlpDbContext db, long deviceId, PuConfigDtoBase pu, CancellationToken ct)
        {
            db.PuDevices.Add(new PuDeviceEntity
            {
                DeviceId = deviceId,
                Priority = pu.Priority,
                PictureSwitchTime = pu.PictureSwitchTime,
                PageCount = pu.PageCount,
                SwapX = pu.SwapX,
                SwapY = pu.SwapY,
                Brightness = pu.Brightness,
                BrightnessSleep = pu.BrightnessSleep,
                SleepTimeout = pu.SleepTimeout
            });

            if(pu.Channels is { Count: > 0 })
            {
                var channels = pu.Channels.Select(ch => new PuChannelEntity
                {
                    Local = ch.Local,
                    Name = ch.Name ?? string.Empty,
                    AdlpIndex = ch.Index,
                    Type = ch.Type
                }).ToList();

                db.PuChannels.AddRange(channels);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                db.PuDeviceChannels.AddRange(channels.Select((ch, position) => new PuDeviceChannelEntity
                {
                    DeviceId = deviceId,
                    ChannelId = ch.Id,
                    Position = position
                }));
            }

            if(pu.Groups is { Count: > 0 })
            {
                var groups = pu.Groups.Select(group => (Dto: group, Entity: new PuGroupEntity
                {
                    Local = group.Local,
                    AdlpIndex = group.Index
                })).ToList();

                db.PuGroups.AddRange(groups.Select(x => x.Entity));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                foreach(var item in groups)
                {
                    db.PuDeviceGroups.Add(new PuDeviceGroupEntity
                    {
                        DeviceId = deviceId,
                        GroupId = item.Entity.Id,
                        Position = item.Dto.Local
                    });

                    if(item.Dto.Channels is { Count: > 0 })
                    {
                        db.PuGroupChannels.AddRange(item.Dto.Channels.Select((channelAdlpIndex, index) =>
                            new PuGroupChannelEntity
                            {
                                GroupId = item.Entity.Id,
                                ChannelAdlpIndex = channelAdlpIndex,
                                Slot = index + 1
                            }));
                    }
                }
            }

            if(pu.Pictures is { Count: > 0 })
            {
                var pictures = pu.Pictures.Select(picture => (Dto: picture, Entity: new PuPictureEntity
                {
                    Local = picture.Local,
                    Name = picture.Name ?? string.Empty
                })).ToList();

                db.PuPictures.AddRange(pictures.Select(x => x.Entity));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                db.PuDevicePictures.AddRange(pictures.Select((item, position) => new PuDevicePictureEntity
                {
                    DeviceId = deviceId,
                    PictureId = item.Entity.Id,
                    Position = position
                }));
            }

            // Кнопки существуют только у цветного ПУ.
            if(pu is PuColorConfigDto color && color.Buttons is { Count: > 0 })
            {
                var buttons = color.Buttons.Select(button => (Dto: button, Entity: new PuButtonEntity
                {
                    Local = button.Local,
                    Page = button.Page,
                    LocalChannel = button.LocalChannel,
                    PosX = button.PosX,
                    PosY = button.PosY,
                    Icon = button.Icon,
                    Color = button.Color
                })).ToList();

                db.PuButtons.AddRange(buttons.Select(x => x.Entity));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                db.PuDeviceButtons.AddRange(buttons.Select((item, position) => new PuDeviceButtonEntity
                {
                    DeviceId = deviceId,
                    ButtonId = item.Entity.Id,
                    Position = position
                }));

                db.PuButtonChannels.AddRange(buttons
                    .Where(x => x.Dto.LocalChannel > 0)
                    .Select(x => new PuButtonChannelEntity
                    {
                        DeviceId = deviceId,
                        ButtonId = x.Entity.Id,
                        ChannelLocal = x.Dto.LocalChannel
                    }));
            }
        }

        private static async Task SaveExecDependentsAsync(
            AdlpDbContext db, long deviceId, ExecConfigDto exec, CancellationToken ct)
        {
            db.ExecDevices.Add(new ExecDeviceEntity
            {
                DeviceId = deviceId,
                BaseChannel = exec.BaseChannel ?? string.Empty
            });

            var streamIndexByPackedId = new Dictionary<int, int>();
            if(exec.Streams is { Count: > 0 })
            {
                var streams = exec.Streams.Select(stream => new ExecStreamEntity
                {
                    StreamIndex = stream.Index,
                    Protocol = stream.Protocol ?? "нет",
                    Universe = stream.Universe,
                    Address = stream.Address
                }).ToList();

                db.ExecStreams.AddRange(streams);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                db.ExecDeviceStreams.AddRange(streams.Select((stream, position) => new ExecDeviceStreamEntity
                {
                    DeviceId = deviceId,
                    StreamId = stream.Id,
                    Position = position
                }));

                foreach(var stream in exec.Streams)
                    streamIndexByPackedId[stream.GetPackedStreamId()] = stream.Index;
            }

            if(exec.Channels is { Count: > 0 })
            {
                var channels = exec.Channels.Select(channel => (Dto: channel, Entity: new ExecChannelEntity
                {
                    Local = channel.Local,
                    GlobalIndex = channel.GlobalIndex,
                    Name = channel.Name ?? string.Empty,
                    Control = channel.Control ?? "adlp",
                    Wide = channel.Wide,
                    Patch = channel.Patch,
                    Preheat = channel.Preheat,
                    LimitValue = channel.Limit,
                    Curve = channel.Curve,
                    SwitchDelay = channel.SwitchDelay
                })).ToList();

                db.ExecChannels.AddRange(channels.Select(x => x.Entity));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                db.ExecDeviceChannels.AddRange(channels.Select((item, position) => new ExecDeviceChannelEntity
                {
                    DeviceId = deviceId,
                    ChannelId = item.Entity.Id,
                    Position = position
                }));

                db.ExecChannelStreams.AddRange(channels
                    .Where(item => item.Dto.StreamId != 0 && streamIndexByPackedId.ContainsKey(item.Dto.StreamId))
                    .Select(item => new ExecChannelStreamEntity
                    {
                        DeviceId = deviceId,
                        ChannelId = item.Entity.Id,
                        StreamIndex = streamIndexByPackedId[item.Dto.StreamId]
                    }));
            }
        }

        private static async Task SaveNetGateDependentsAsync(
            AdlpDbContext db, long deviceId, NetGateConfigDto netGate, CancellationToken ct)
        {
            db.NetGateDevices.Add(new NetGateDeviceEntity
            {
                DeviceId = deviceId,
                ConveyorCount = netGate.ConveyorCount
            });

            if(netGate.Conveyors is { Count: > 0 })
            {
                db.NetGateConveyors.AddRange(netGate.Conveyors.Select(conveyor => new NetGateConveyorEntity
                {
                    DeviceId = deviceId,
                    Local = conveyor.Local,
                    SourceAProtocol = conveyor.SourceA?.Protocol ?? "нет",
                    SourceAUniverse = conveyor.SourceA?.Universe ?? 0,
                    SourceBProtocol = conveyor.SourceB?.Protocol ?? "нет",
                    SourceBUniverse = conveyor.SourceB?.Universe ?? 0,
                    SourceCProtocol = conveyor.SourceC?.Protocol ?? "нет",
                    SourceCUniverse = conveyor.SourceC?.Universe ?? 0,
                    DestinationProtocol = conveyor.Destination?.Protocol ?? "нет",
                    DestinationUniverse = conveyor.Destination?.Universe ?? 0,
                    SourceSelect = conveyor.SourceSelect,
                    SumType = conveyor.SumType,
                    Frequency = conveyor.Frequency,
                    Recordable = conveyor.Recordable,
                    Timeouted = conveyor.Timeouted,
                    RdmEnabled = conveyor.RdmEnabled,
                    SumBFrom = conveyor.SumBFrom,
                    SumBTo = conveyor.SumBTo,
                    SumCFrom = conveyor.SumCFrom,
                    SumCTo = conveyor.SumCTo
                }));
            }

            if(netGate.Channels is { Count: > 0 })
            {
                db.NetGateChannels.AddRange(netGate.Channels.Select(channel => new NetGateChannelEntity
                {
                    DeviceId = deviceId,
                    Local = channel.Local,
                    Name = channel.Name ?? string.Empty,
                    AdlpIndex = channel.Index
                }));
            }

            if(netGate.Pictures is { Count: > 0 })
            {
                db.NetGatePictures.AddRange(netGate.Pictures.Select(picture => new NetGatePictureEntity
                {
                    DeviceId = deviceId,
                    Local = picture.Local,
                    Picture = picture.Picture,
                    FadeIn = picture.FadeIn,
                    FadeOut = picture.FadeOut,
                    Mux1 = picture.Mux1,
                    Mux2 = picture.Mux2,
                    Mux3 = picture.Mux3,
                    Mux4 = picture.Mux4
                }));
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        public async Task<(string OwnAddress, List<string> Subscriptions)> GetMulticastSettingsAsync(long deviceId, CancellationToken ct = default)
        {
            await using var db = CreateDbContext();

            string ownAddress = await db.DeviceMulticastAddresses
                .AsNoTracking()
                .Where(x => x.DeviceId == deviceId)
                .Select(x => x.MultiCastAddress)
                .FirstOrDefaultAsync(ct) ?? string.Empty;

            var subscriptions = await db.DeviceMulticastSubscriptions
                .AsNoTracking()
                .Where(x => x.DeviceId == deviceId)
                .Select(x => x.MulticastAddress)
                .ToListAsync(ct);

            return (ownAddress, subscriptions);
        }

        public static string GetConfigTypeFromDeviceName(string deviceName)
        {
            string type = deviceName.Trim()
                .Replace(" ", "")
                .ToUpperInvariant();

            return type switch
            {
                "PU" => TypePu,
                "PU6" => TypePu6,
                "PUBW" => TypePuBW,
                "IKB" => TypeIkb,
                "DIM220" => TypeDimmer220,
                "DIMCABINET" => TypeDimmerCabinet,
                "NETGATE" => TypeNetGate,
                "EXEC" => TypeExec,

                _ => throw new NotSupportedException(
                    $"Неизвестный тип устройства: {deviceName}")
            };
        }

        public async Task<long> GetOrCreateDeviceIdAsync(string? pkListUuid, int block, string deviceName, string? ipAddress = null, string? macAddress = null, CancellationToken ct = default)
        {
            await using var db = CreateDbContext();
            await PrepareConnectionAsync(db, ct);

            string configType = GetConfigTypeFromDeviceName(deviceName);

            var query = db.Devices
                .Where(x => x.Block == block &&
                            x.ConfigType == configType);

            if(!string.IsNullOrWhiteSpace(pkListUuid))
            {
                pkListUuid = pkListUuid.Trim();

                bool uuidExists = await db.ListUuids
                    .AnyAsync(x => x.PkListUuid == pkListUuid, ct);

                if(!uuidExists)
                    throw new InvalidOperationException(
                        $"PKlistUUID '{pkListUuid}' отсутствует в listUUID.");

                query = query.Where(x => x.PkListUuid == pkListUuid);
            }
            else if(!string.IsNullOrWhiteSpace(macAddress))
            {
                query = query.Where(x => x.Mac == macAddress.Trim());
            }
            else if(!string.IsNullOrWhiteSpace(ipAddress))
            {
                query = query.Where(x => x.Ip == ipAddress.Trim());
            }
            else
            {
                throw new InvalidOperationException(
                    "Для поиска устройства необходимо указать PKlistUUID, MAC или IP.");
            }

            var ids = await query
                .Select(x => x.Id)
                .Take(2)
                .ToListAsync(ct);

            if(ids.Count > 1)
                throw new InvalidOperationException(
                    "Найдено несколько устройств. Уточните идентификатор.");

            if(ids.Count == 1)
                return ids[0];

            var device = new DeviceEntity
            {
                PkListUuid = pkListUuid,
                Block = block,
                Name = deviceName,
                DeviceType = deviceName,
                ConfigType = configType,
                Mac = macAddress?.Trim() ?? string.Empty,
                Ip = ipAddress ?? string.Empty,
                Mask = string.Empty,
                Gateway = string.Empty
            };

            db.Devices.Add(device);
            await db.SaveChangesAsync(ct);

            return device.Id;
        }

        // Удаляет дочерние конфигурации перед повторным сохранением. Общие справочники
        // каналов/групп/картин/кнопок очищаются только после удаления связей и если они не используются.
        private static async Task DeleteDependentsAsync(AdlpDbContext db, long deviceId, CancellationToken ct)
        {
            await db.NetGatePictures.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.NetGateChannels.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.NetGateConveyors.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.NetGateDevices.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);

            await db.PuButtonChannels.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.PuDeviceButtons.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.PuButtons.Where(button => !db.PuDeviceButtons.Any(link => link.ButtonId == button.Id))
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);

            await db.PuGroupChannels
                .Where(channel => db.PuDeviceGroups.Any(link => link.DeviceId == deviceId && link.GroupId == channel.GroupId))
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.PuDeviceGroups.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.PuGroups.Where(group => !db.PuDeviceGroups.Any(link => link.GroupId == group.Id))
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);

            await db.PuDevicePictures.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.PuPictures.Where(picture => !db.PuDevicePictures.Any(link => link.PictureId == picture.Id))
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);

            await db.PuDeviceChannels.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.PuChannels.Where(channel => !db.PuDeviceChannels.Any(link => link.ChannelId == channel.Id))
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.PuDevices.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);

            await db.ExecChannelStreams.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.ExecDeviceChannels.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.ExecChannels.Where(channel => !db.ExecDeviceChannels.Any(link => link.ChannelId == channel.Id))
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.ExecDeviceStreams.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.ExecStreams.Where(stream => !db.ExecDeviceStreams.Any(link => link.StreamId == stream.Id))
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await db.ExecDevices.Where(x => x.DeviceId == deviceId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        }

        // ---------------------------------------------------------------------
        // Загрузка
        // ---------------------------------------------------------------------

        public async Task<DeviceConfigDtoBase?> LoadAsync(long deviceId, CancellationToken ct = default)
        {
            await using var db = CreateDbContext();
            var device = await db.Devices.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == deviceId, ct)
                .ConfigureAwait(false);
            if(device == null)
                return null;

            DeviceConfigDtoBase dto = device.ConfigType switch
            {
                TypePu6 => await LoadPuAsync<Pu6ConfigDto>(db, device, ct).ConfigureAwait(false),
                TypePuBW => await LoadPuAsync<PuBWConfigDto>(db, device, ct).ConfigureAwait(false),
                TypePu => await LoadPuAsync<PuColorConfigDto>(db, device, ct).ConfigureAwait(false),
                TypeIkb => await LoadExecAsync<IkbConfigDto>(db, device, ct).ConfigureAwait(false),
                TypeDimmer220 => await LoadExecAsync<Dimmer220ConfigDto>(db, device, ct).ConfigureAwait(false),
                TypeDimmerCabinet => await LoadExecAsync<DimmerCabinetConfigDto>(db, device, ct).ConfigureAwait(false),
                TypeExec => await LoadExecAsync<ExecConfigDto>(db, device, ct).ConfigureAwait(false),
                TypeNetGate => await LoadNetGateAsync(db, device, ct).ConfigureAwait(false),
                _ => throw new NotSupportedException($"Неизвестный ConfigType: '{device.ConfigType}'.")
            };

            return dto;
        }

        /// <summary>
        /// Создаёт SID в формате старого триггера MySQL:
        /// шесть случайных HEX-символов и два контрольных символа MD5.
        /// </summary>
        public async Task<ListSidEntity> CreateListSidAsync(
            string nameObjSid,
            string comment,
            CancellationToken ct = default)
        {
            if(_dbType != DatabaseType.MySQL)
                throw new NotSupportedException("Создание SID поддерживается только в MySQL.");

            nameObjSid = nameObjSid?.Trim() ?? string.Empty;
            if(nameObjSid.Length == 0 || nameObjSid.Length > 64)
                throw new ArgumentException("Название SID должно содержать от 1 до 64 символов.", nameof(nameObjSid));

            comment ??= string.Empty;
            if(comment.Length > 255)
                throw new ArgumentException("Комментарий не должен превышать 255 символов.", nameof(comment));

            await using var db = CreateDbContext();
            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);

            // 24 случайных бита делают коллизии крайне маловероятными.
            // Проверка перед INSERT позволяет выдать понятную ошибку вместо повторного ключа.
            string generatedKey = string.Empty;
            for(int attempt = 0; attempt < 10; attempt++)
            {
                string candidate = DeviceIdentityGenerator.GenerateSid();
                bool exists = await db.ListSids.AsNoTracking()
                    .AnyAsync(x => x.PkListSid == candidate, ct)
                    .ConfigureAwait(false);

                if(!exists)
                {
                    generatedKey = candidate;
                    break;
                }
            }

            if(generatedKey.Length == 0)
                throw new InvalidOperationException("Не удалось сгенерировать уникальный SID после 10 попыток.");

            var entity = new ListSidEntity
            {
                PkListSid = generatedKey,
                NameObjSid = nameObjSid,
                IdTxtDCon = 10000,
                Comment = comment,
                RegWebUser = GetDatabaseAuditUser(),
                DateRec = DateTime.UtcNow
            };

            db.ListSids.Add(entity);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            return await db.ListSids.AsNoTracking()
                .SingleAsync(x => x.PkListSid == generatedKey, ct)
                .ConfigureAwait(false);
        }

        public async Task<List<ListSidEntity>> GetListSidsAsync(CancellationToken ct = default)
        {
            await using var db = CreateDbContext();

            return await db.ListSids
                .AsNoTracking()
                .OrderBy(x => x.NameObjSid)
                .ToListAsync(ct);
        }

        private static void CopyCommonToDto(DeviceEntity device, DeviceConfigDtoBase dto)
        {
            dto.Id = device.Id;
            dto.PkListUuid = device.PkListUuid;
            dto.Name = device.Name;
            dto.PkListSid = device.PkListSid;
            dto.Mac = device.Mac;
            dto.Ip = device.Ip;
            dto.Mask = device.Mask;
            dto.Gateway = device.Gateway;
            dto.Block = device.Block;
        }

        private static async Task<TPu> LoadPuAsync<TPu>(
            AdlpDbContext db, DeviceEntity device, CancellationToken ct)
            where TPu : PuConfigDtoBase, new()
        {
            var dto = new TPu();
            CopyCommonToDto(device, dto);

            var pu = await db.PuDevices.AsNoTracking()
                .SingleOrDefaultAsync(x => x.DeviceId == device.Id, ct).ConfigureAwait(false);
            if(pu != null)
            {
                dto.Priority = pu.Priority;
                dto.PictureSwitchTime = pu.PictureSwitchTime;
                dto.PageCount = pu.PageCount;
                dto.SwapX = pu.SwapX;
                dto.SwapY = pu.SwapY;
                dto.Brightness = pu.Brightness;
                dto.BrightnessSleep = pu.BrightnessSleep;
                dto.SleepTimeout = pu.SleepTimeout;
            }

            var channelRows = await (from link in db.PuDeviceChannels.AsNoTracking()
                                     join channel in db.PuChannels.AsNoTracking() on link.ChannelId equals channel.Id
                                     where link.DeviceId == device.Id
                                     orderby link.Position
                                     select new { channel.Local, channel.Name, channel.AdlpIndex, channel.Type })
                .ToListAsync(ct).ConfigureAwait(false);
            dto.Channels = channelRows.Select(x => new LiveControlChannelCfg
            {
                Local = x.Local,
                Name = x.Name,
                Index = x.AdlpIndex,
                Type = x.Type
            }).ToList();

            var groupLinks = await db.PuDeviceGroups.AsNoTracking()
                .Where(x => x.DeviceId == device.Id)
                .OrderBy(x => x.Position)
                .ToListAsync(ct).ConfigureAwait(false);
            var groupIds = groupLinks.Select(x => x.GroupId).ToList();
            var groupsById = groupIds.Count == 0
                ? new Dictionary<long, PuGroupEntity>()
                : await db.PuGroups.AsNoTracking().Where(x => groupIds.Contains(x.Id))
                    .ToDictionaryAsync(x => x.Id, ct).ConfigureAwait(false);
            var groupChannelRows = groupIds.Count == 0
                ? new List<PuGroupChannelEntity>()
                : await db.PuGroupChannels.AsNoTracking().Where(x => groupIds.Contains(x.GroupId))
                    .OrderBy(x => x.Slot).ToListAsync(ct).ConfigureAwait(false);

            dto.Groups = groupLinks
                .Where(link => groupsById.ContainsKey(link.GroupId))
                .Select(link =>
                {
                    var group = groupsById[link.GroupId];
                    return new LiveControlGroupCfg
                    {
                        Local = group.Local,
                        Index = group.AdlpIndex,
                        Channels = groupChannelRows.Where(x => x.GroupId == group.Id)
                            .OrderBy(x => x.Slot)
                            .Select(x => x.ChannelAdlpIndex)
                            .ToList()
                    };
                }).ToList();

            var pictureRows = await (from link in db.PuDevicePictures.AsNoTracking()
                                     join picture in db.PuPictures.AsNoTracking() on link.PictureId equals picture.Id
                                     where link.DeviceId == device.Id
                                     orderby link.Position
                                     select new { picture.Local, picture.Name })
                .ToListAsync(ct).ConfigureAwait(false);
            dto.Pictures = pictureRows.Select(x => new LiveControlPictureCfg
            {
                Local = x.Local,
                Name = x.Name
            }).ToList();

            if(dto is PuColorConfigDto color)
            {
                var buttonRows = await (from link in db.PuDeviceButtons.AsNoTracking()
                                        join button in db.PuButtons.AsNoTracking() on link.ButtonId equals button.Id
                                        where link.DeviceId == device.Id
                                        orderby link.Position
                                        select new
                                        {
                                            button.Local,
                                            button.Page,
                                            button.LocalChannel,
                                            button.PosX,
                                            button.PosY,
                                            button.Icon,
                                            button.Color
                                        })
                    .ToListAsync(ct).ConfigureAwait(false);

                color.Buttons = buttonRows.Select(x => new LiveControlButtonCfg
                {
                    Local = x.Local,
                    Page = x.Page,
                    LocalChannel = x.LocalChannel,
                    PosX = x.PosX,
                    PosY = x.PosY,
                    Icon = x.Icon,
                    Color = x.Color
                }).ToList();
            }

            return dto;
        }

        private static async Task<TExec> LoadExecAsync<TExec>(
            AdlpDbContext db, DeviceEntity device, CancellationToken ct)
            where TExec : ExecConfigDto, new()
        {
            var dto = new TExec();
            CopyCommonToDto(device, dto);

            var execDevice = await db.ExecDevices.AsNoTracking()
                .SingleOrDefaultAsync(x => x.DeviceId == device.Id, ct).ConfigureAwait(false);
            dto.BaseChannel = execDevice?.BaseChannel ?? string.Empty;

            var streamRows = await (from link in db.ExecDeviceStreams.AsNoTracking()
                                    join stream in db.ExecStreams.AsNoTracking() on link.StreamId equals stream.Id
                                    where link.DeviceId == device.Id
                                    orderby link.Position
                                    select new { stream.StreamIndex, stream.Protocol, stream.Universe, stream.Address })
                .ToListAsync(ct).ConfigureAwait(false);
            dto.Streams = streamRows.Select(x => new LiveStreamCfg
            {
                Index = x.StreamIndex,
                Protocol = x.Protocol,
                Universe = x.Universe,
                Address = x.Address
            }).ToList();

            var streamPackedIds = dto.Streams
                .GroupBy(x => x.Index)
                .ToDictionary(x => x.Key, x => x.First().GetPackedStreamId());
            var channelStreamRows = await db.ExecChannelStreams.AsNoTracking()
                .Where(x => x.DeviceId == device.Id)
                .ToListAsync(ct).ConfigureAwait(false);
            var streamIndexByChannelId = channelStreamRows
                .GroupBy(x => x.ChannelId)
                .ToDictionary(x => x.Key, x => x.First().StreamIndex);

            var channelRows = await (from link in db.ExecDeviceChannels.AsNoTracking()
                                     join channel in db.ExecChannels.AsNoTracking() on link.ChannelId equals channel.Id
                                     where link.DeviceId == device.Id
                                     orderby link.Position
                                     select new
                                     {
                                         link.ChannelId,
                                         channel.Local,
                                         channel.GlobalIndex,
                                         channel.Name,
                                         channel.Control,
                                         channel.Wide,
                                         channel.Patch,
                                         channel.Preheat,
                                         channel.LimitValue,
                                         channel.Curve,
                                         channel.SwitchDelay
                                     })
                .ToListAsync(ct).ConfigureAwait(false);

            dto.Channels = channelRows.Select(x =>
            {
                int streamId = streamIndexByChannelId.TryGetValue(x.ChannelId, out var streamIndex)
                    && streamPackedIds.TryGetValue(streamIndex, out var packedId)
                    ? packedId
                    : 0;

                return new LiveChannelCfg
                {
                    Local = x.Local,
                    GlobalIndex = x.GlobalIndex,
                    Name = x.Name,
                    Control = x.Control,
                    Wide = x.Wide,
                    StreamId = streamId,
                    Patch = x.Patch,
                    Preheat = x.Preheat,
                    Limit = x.LimitValue,
                    Curve = x.Curve,
                    SwitchDelay = x.SwitchDelay
                };
            }).ToList();

            return dto;
        }

        private static async Task<NetGateConfigDto> LoadNetGateAsync(
            AdlpDbContext db, DeviceEntity device, CancellationToken ct)
        {
            var dto = new NetGateConfigDto();
            CopyCommonToDto(device, dto);

            var netGate = await db.NetGateDevices.AsNoTracking()
                .SingleOrDefaultAsync(x => x.DeviceId == device.Id, ct).ConfigureAwait(false);
            dto.ConveyorCount = netGate?.ConveyorCount ?? 0;

            var conveyorRows = await db.NetGateConveyors.AsNoTracking()
                .Where(x => x.DeviceId == device.Id)
                .OrderBy(x => x.Local)
                .ToListAsync(ct).ConfigureAwait(false);
            dto.Conveyors = conveyorRows.Select(x => new NetGateConveyorCfg
            {
                Local = x.Local,
                SourceA = new NetGateSourceCfg { Protocol = x.SourceAProtocol, Universe = x.SourceAUniverse },
                SourceB = new NetGateSourceCfg { Protocol = x.SourceBProtocol, Universe = x.SourceBUniverse },
                SourceC = new NetGateSourceCfg { Protocol = x.SourceCProtocol, Universe = x.SourceCUniverse },
                Destination = new NetGateSourceCfg { Protocol = x.DestinationProtocol, Universe = x.DestinationUniverse },
                SourceSelect = x.SourceSelect,
                SumType = x.SumType,
                Frequency = x.Frequency,
                Recordable = x.Recordable,
                Timeouted = x.Timeouted,
                RdmEnabled = x.RdmEnabled,
                SumBFrom = x.SumBFrom,
                SumBTo = x.SumBTo,
                SumCFrom = x.SumCFrom,
                SumCTo = x.SumCTo
            }).ToList();

            dto.Channels = await db.NetGateChannels.AsNoTracking()
                .Where(x => x.DeviceId == device.Id)
                .OrderBy(x => x.Local)
                .Select(x => new NetGateChannelCfg
                {
                    Local = x.Local,
                    Name = x.Name,
                    Index = x.AdlpIndex
                })
                .ToListAsync(ct).ConfigureAwait(false);

            dto.Pictures = await db.NetGatePictures.AsNoTracking()
                .Where(x => x.DeviceId == device.Id)
                .OrderBy(x => x.Local)
                .Select(x => new NetGatePictureCfg
                {
                    Local = x.Local,
                    Picture = x.Picture,
                    FadeIn = x.FadeIn,
                    FadeOut = x.FadeOut,
                    Mux1 = x.Mux1,
                    Mux2 = x.Mux2,
                    Mux3 = x.Mux3,
                    Mux4 = x.Mux4
                })
                .ToListAsync(ct).ConfigureAwait(false);

            return dto;
        }

        // ---------------------------------------------------------------------
        // Список, поиск, удаление
        // ---------------------------------------------------------------------

        /// <summary>Возвращает общий каталог параметров с привязками к типам устройств.</summary>
        /// <summary>Возвращает общий каталог параметров и описаний.</summary>
        public async Task<List<DeviceParameterCatalogRow>> GetDeviceParametersAsync(CancellationToken ct = default)
        {
            await using var db = CreateDbContext();
            return await (
                from parameter in db.DeviceParameters.AsNoTracking()
                join description in db.DeviceParameterDescriptions.AsNoTracking()
                    on parameter.DescriptionId equals description.Id
                orderby parameter.ObjectType, parameter.Index
                select new DeviceParameterCatalogRow
                {
                    Index = parameter.Index,
                    ObjectType = parameter.ObjectType,
                    CanGet = parameter.CanGet,
                    CanSet = parameter.CanSet,
                    DataType = parameter.DataType,
                    JsonName = parameter.JsonName,
                    Name = parameter.Name,
                    ValueRange = parameter.ValueRange,
                    Description = description.Description,
                    Language = description.Language,
                    IsPresentDc96 = parameter.IsPresentDc96,
                    IsPresentDim220 = parameter.IsPresentDim220,
                    IsPresentIkb = parameter.IsPresentIkb,
                    IsPresentPixelgate = parameter.IsPresentPixelgate,
                    IsPresentMobigate = parameter.IsPresentMobigate,
                    IsPresentNetgate = parameter.IsPresentNetgate,
                    IsPresentNetgate8 = parameter.IsPresentNetgate8,
                    IsPresentPictgate = parameter.IsPresentPictgate,
                    IsPresentPu24 = parameter.IsPresentPu24,
                    IsPresentPu6 = parameter.IsPresentPu6
                }).ToListAsync(ct).ConfigureAwait(false);
        }

        /// <summary>Сохраняет параметры и описания в двух связанных таблицах.</summary>
        public async Task SaveDeviceParametersAsync(
            IReadOnlyCollection<DeviceParameterCatalogRow> parameters,
            CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            var rows = parameters.ToList();

            foreach(var row in rows)
            {
                if(row.Index < 0)
                    throw new ArgumentException("Индекс параметра не может быть отрицательным.");
                if(string.IsNullOrWhiteSpace(row.ObjectType) ||
                   string.IsNullOrWhiteSpace(row.DataType) ||
                   string.IsNullOrWhiteSpace(row.JsonName) ||
                   string.IsNullOrWhiteSpace(row.Name))
                {
                    throw new ArgumentException(
                        "Заполните индекс, тип объекта, тип данных, имя JSON и название параметра.");
                }

                row.ObjectType = row.ObjectType.Trim().ToUpperInvariant();
                row.DataType = row.DataType.Trim();
                row.JsonName = row.JsonName.Trim();
                row.Name = row.Name.Trim();
                row.ValueRange = row.ValueRange?.Trim() ?? string.Empty;
                row.Description = row.Description?.Trim() ?? string.Empty;
                row.Language = string.IsNullOrWhiteSpace(row.Language) ? "РУ" : row.Language.Trim().ToUpperInvariant();
            }

            var duplicate = rows.GroupBy(
                x => (Object: x.ObjectType, x.Index))
                .FirstOrDefault(group => group.Count() > 1);
            if(duplicate != null)
            {
                throw new ArgumentException(
                    $"Параметр {duplicate.Key.Object}/{duplicate.Key.Index} указан более одного раза.");
            }

            await using var db = CreateDbContext();
            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);
            await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            try
            {
                db.DeviceParameters.RemoveRange(
                    await db.DeviceParameters.ToListAsync(ct).ConfigureAwait(false));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                db.DeviceParameterDescriptions.RemoveRange(
                    await db.DeviceParameterDescriptions.ToListAsync(ct).ConfigureAwait(false));
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                var descriptions = rows
                    .Select(row => new { row.Description, row.Language })
                    .Distinct()
                    .Select(description => new DeviceParameterDescriptionEntity
                    {
                        Description = description.Description,
                        Language = description.Language
                    })
                    .ToList();

                db.DeviceParameterDescriptions.AddRange(descriptions);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);

                var descriptionMap = descriptions.ToDictionary(
                    x => (x.Description, x.Language), x => x.Id);

                db.DeviceParameters.AddRange(rows.Select(row => new DeviceParameterEntity
                {
                    Index = row.Index,
                    ObjectType = row.ObjectType,
                    DataType = row.DataType,
                    JsonName = row.JsonName,
                    Name = row.Name,
                    ValueRange = row.ValueRange,
                    DescriptionId = descriptionMap[(row.Description, row.Language)],
                    CanGet = row.CanGet,
                    CanSet = row.CanSet,
                    IsPresentDc96 = row.IsPresentDc96,
                    IsPresentDim220 = row.IsPresentDim220,
                    IsPresentIkb = row.IsPresentIkb,
                    IsPresentPixelgate = row.IsPresentPixelgate,
                    IsPresentMobigate = row.IsPresentMobigate,
                    IsPresentNetgate = row.IsPresentNetgate,
                    IsPresentNetgate8 = row.IsPresentNetgate8,
                    IsPresentPictgate = row.IsPresentPictgate,
                    IsPresentPu24 = row.IsPresentPu24,
                    IsPresentPu6 = row.IsPresentPu6
                }));

                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                await tx.CommitAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        public async Task<List<DeviceHeader>> GetAllHeadersAsync(CancellationToken ct = default)
        {
            await using var db = CreateDbContext();
            return await db.Devices.AsNoTracking()
                .OrderBy(x => x.ConfigType)
                .ThenBy(x => x.Mac)
                .Select(x => new DeviceHeader
                {
                    Id = x.Id,
                    ConfigType = x.ConfigType,
                    Name = x.Name,
                    DeviceType = x.DeviceType,
                    Mac = x.Mac,
                    Ip = x.Ip,
                    Mask = x.Mask,
                    Gateway = x.Gateway,
                    Block = x.Block
                })
                .ToListAsync(ct).ConfigureAwait(false);
        }

        public async Task SaveMulticastSettingsAsync(long deviceId, string? ownAddress, IReadOnlyCollection<string> subscriptions, CancellationToken ct = default)
        {
            if(deviceId <= 0)
                throw new ArgumentOutOfRangeException(nameof(deviceId));

            ArgumentNullException.ThrowIfNull(subscriptions);

            var addresses = subscriptions
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if(addresses.Count > 32)
                throw new ArgumentException(
                    "Максимальное количество подписок — 32.");

            ownAddress = string.IsNullOrWhiteSpace(ownAddress)
                ? string.Empty
                : ownAddress.Trim();

            if(ownAddress.Length > 0 && !IsMulticastAddress(ownAddress))
                throw new ArgumentException(
                    "Некорректный собственный multicast-адрес.");

            foreach(var address in addresses)
            {
                if(!IsMulticastAddress(address))
                    throw new ArgumentException(
                        $"Некорректный multicast-адрес: {address}");
            }

            await using var db = CreateDbContext();

            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);

            if(!await db.Devices.AnyAsync(x => x.Id == deviceId, ct))
                throw new InvalidOperationException(
                    $"Устройство с Id={deviceId} не найдено.");

            await using var tx =
                await db.Database.BeginTransactionAsync(ct);

            try
            {
                var own = await db.DeviceMulticastAddresses
                    .FindAsync(new object[] { deviceId }, ct);

                if(!string.IsNullOrEmpty(ownAddress))
                {
                    var ownerId = await db.DeviceMulticastAddresses
                        .Where(x =>
                            x.MultiCastAddress == ownAddress &&
                            x.DeviceId != deviceId)
                        .Select(x => (long?)x.DeviceId)
                        .FirstOrDefaultAsync(ct);

                    if(ownerId.HasValue)
                    {
                        throw new InvalidOperationException(
                            $"Multicast-адрес {ownAddress} уже назначен " +
                            $"устройству Id={ownerId.Value}.");
                    }
                }

                bool ownChanged;

                if(string.IsNullOrEmpty(ownAddress))
                {
                    ownChanged = own != null;
                }
                else
                {
                    ownChanged = own == null ||
                        !string.Equals(
                            own.MultiCastAddress,
                            ownAddress,
                            StringComparison.OrdinalIgnoreCase);
                }

                var oldAddresses = await db.DeviceMulticastSubscriptions
                    .Where(x => x.DeviceId == deviceId)
                    .Select(x => x.MulticastAddress)
                    .ToListAsync(ct);

                bool subscriptionsChanged =
                    !new HashSet<string>(oldAddresses, StringComparer.OrdinalIgnoreCase)
                        .SetEquals(addresses);

                if(!ownChanged && !subscriptionsChanged)
                {
                    await tx.CommitAsync(ct);
                    return;
                }

                if(ownChanged)
                {
                    if(string.IsNullOrEmpty(ownAddress))
                    {
                        if(own != null)
                            db.DeviceMulticastAddresses.Remove(own);
                    }
                    else if(own == null)
                    {
                        db.DeviceMulticastAddresses.Add(
                            new DeviceMulticastAddressEntity
                            {
                                DeviceId = deviceId,
                                MultiCastAddress = ownAddress
                            });
                    }
                    else
                    {
                        own.MultiCastAddress = ownAddress;
                    }
                }

                if(subscriptionsChanged)
                {
                    var oldSubscriptions =
                        await db.DeviceMulticastSubscriptions
                            .Where(x => x.DeviceId == deviceId)
                            .ToListAsync(ct);

                    db.DeviceMulticastSubscriptions.RemoveRange(
                        oldSubscriptions);

                    db.DeviceMulticastSubscriptions.AddRange(
                        addresses.Select((address) =>
                            new DeviceMulticastSubscriptionEntity
                            {
                                DeviceId = deviceId,
                                MulticastAddress = address
                            }));
                }

                await db.SaveChangesAsync(ct);

                await tx.CommitAsync(ct);
            }
            catch(Exception ex) when(IsMulticastAddressInUse(ex))
            {
                await tx.RollbackAsync(CancellationToken.None);

                // Адрес успели занять между проверкой и записью (или сработал триггер БД).
                long? ownerId = null;

                try
                {
                    if(!string.IsNullOrEmpty(ownAddress))
                        ownerId = await GetMulticastAddressOwnerAsync(
                            ownAddress, deviceId, CancellationToken.None);
                }
                catch
                {
                    // Владелец нужен только для текста сообщения.
                }

                throw new MulticastAddressInUseException(ownAddress, ownerId, ex);
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw;
            }
        }

        /// <summary>
        /// Ошибка БД «multicast-адрес уже занят»: SIGNAL из триггера
        /// (MULTICAST_ADDRESS_ALREADY_IN_USE, SQLSTATE 45000, код 1644)
        /// или нарушение уникального индекса по адресу.
        /// Определяется по тексту ошибки, чтобы не зависеть от конкретного драйвера БД.
        /// </summary>
        private static bool IsMulticastAddressInUse(Exception ex)
        {
            for(var e = ex; e != null; e = e.InnerException)
            {
                if(e is not DbException db)
                    continue;

                string m = db.Message ?? string.Empty;

                if(m.Contains("MULTICAST_ADDRESS_ALREADY_IN_USE", StringComparison.OrdinalIgnoreCase))
                    return true;

                if(m.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase) &&
                   m.Contains("MulticastAddress", StringComparison.OrdinalIgnoreCase))
                    return true;

                if(m.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase) &&
                   m.Contains("MulticastAddress", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static bool IsMulticastAddress(string address)
        {
            if(!System.Net.IPAddress.TryParse(address, out var ip) ||
               ip.AddressFamily !=
                   System.Net.Sockets.AddressFamily.InterNetwork)
                return false;

            byte[] bytes = ip.GetAddressBytes();

            return bytes[0] >= 224 && bytes[0] <= 239;
        }

        public async Task DeleteAsync(long deviceId, CancellationToken ct = default)
        {
            await using var db = CreateDbContext();
            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);
            await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            try
            {
                await DeleteDependentsAsync(db, deviceId, ct).ConfigureAwait(false);

                var device = await db.Devices.SingleOrDefaultAsync(x => x.Id == deviceId, ct)
                    .ConfigureAwait(false);
                if(device != null)
                    db.Devices.Remove(device);

                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                await tx.CommitAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// Явное удаление таблиц (административная операция). Обычная работа репозитория
        /// не использует ручной SQL. Таблица истории удаляется последней, чтобы EnsureSchemaAsync
        /// смог повторно запустить начальную миграцию после сброса.
        /// </summary>
        public async Task DropSchemaAsync(CancellationToken ct = default)
        {
            await using var db = CreateDbContext();
            await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
            try
            {
                var conn = db.Database.GetDbConnection();
                await ExecuteDdlAsync(conn, _dbType == DatabaseType.SQLite
                    ? "PRAGMA foreign_keys = OFF;"
                    : "SET FOREIGN_KEY_CHECKS = 0;", ct).ConfigureAwait(false);

                string[] tables =
                {
                    "DeviceTypeParameters", "DeviceParameters", "DeviceParameterDescriptions",
                    "DeviceGroupDevices", "DeviceGroups",
                    "NetGatePictures", "NetGateChannels", "NetGateConveyors", "NetGateDevices",
                    "ExecChannelStreams", "ExecDeviceChannels", "ExecChannels",
                    "ExecDeviceStreams", "ExecStreams", "ExecDevices",
                    "PuButtonChannels", "PuDeviceButtons", "PuButtons",
                    "PuDevicePictures", "PuPictures", "PuGroupChannels", "PuDeviceGroups",
                    "PuGroups", "PuDeviceChannels", "PuChannels", "PuDevices",

                    "DeviceMulticastSubscriptions",
                    "DeviceMulticastAddresses",

                    "Devices", "_audit_context", "__EFMigrationsHistory"
                };

                foreach(var table in tables)
                {
                    string quoted = _dbType == DatabaseType.SQLite ? $"\"{table}\"" : $"`{table}`";
                    await ExecuteDdlAsync(conn, $"DROP TABLE IF EXISTS {quoted};", ct).ConfigureAwait(false);
                }

                await ExecuteDdlAsync(conn, _dbType == DatabaseType.SQLite
                    ? "PRAGMA foreign_keys = ON;"
                    : "SET FOREIGN_KEY_CHECKS = 1;", ct).ConfigureAwait(false);
            }
            finally
            {
                await db.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }

        public static string ConfigTypeOf(DeviceConfigDtoBase dto) => dto switch
        {
            Pu6ConfigDto => TypePu6,
            PuBWConfigDto => TypePuBW,
            PuColorConfigDto => TypePu,
            IkbConfigDto => TypeIkb,
            Dimmer220ConfigDto => TypeDimmer220,
            DimmerCabinetConfigDto => TypeDimmerCabinet,
            ExecConfigDto => TypeExec,
            NetGateConfigDto => TypeNetGate,
            _ => throw new NotSupportedException($"Тип {dto.GetType().Name} не поддержан.")
        };

        public async Task<string> GetOrAssignMulticastAddressAsync(long deviceId, CancellationToken ct = default)
        {
            if(deviceId <= 0)
                throw new ArgumentOutOfRangeException(nameof(deviceId));

            await using var db = CreateDbContext();

            await PrepareConnectionAsync(db, ct);

            await using var tx = await db.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable, ct);

            var device = await db.Devices
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == deviceId, ct);

            if(device == null)
                throw new InvalidOperationException(
                    $"Устройство с Id={deviceId} не найдено.");

            var own = await db.DeviceMulticastAddresses
                .SingleOrDefaultAsync(x => x.DeviceId == deviceId, ct);

            if(own != null && !string.IsNullOrWhiteSpace(own.MultiCastAddress))
            {
                await tx.CommitAsync(ct);
                return own.MultiCastAddress;
            }

            var range = GetMulticastAddressRange(device.ConfigType);

            var usedAddresses = await db.DeviceMulticastAddresses
                .AsNoTracking()
                .Where(x => x.DeviceId != deviceId)
                .Select(x => x.MultiCastAddress)
                .ToListAsync(ct);

            var used = new HashSet<string>(
                usedAddresses,
                StringComparer.OrdinalIgnoreCase);

            string? newAddress = null;

            for(int third = range.First; third <= range.Last; third++)
            {
                for(int fourth = 0; fourth <= 255; fourth++)
                {
                    string candidate = $"239.251.{third}.{fourth}";

                    if(!used.Contains(candidate))
                    {
                        newAddress = candidate;
                        break;
                    }
                }

                if(newAddress != null)
                    break;
            }

            if(newAddress == null)
            {
                throw new InvalidOperationException(
                    $"Закончились multicast-адреса для типа {device.ConfigType}. " +
                    $"Диапазон 239.251.{range.First}.0 – " +
                    $"239.251.{range.Last}.0 полностью занят.");
            }

            if(own == null)
            {
                db.DeviceMulticastAddresses.Add(
                    new DeviceMulticastAddressEntity
                    {
                        DeviceId = deviceId,
                        MultiCastAddress = newAddress
                    });
            }
            else
            {
                own.MultiCastAddress = newAddress;
            }

            try
            {
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch(Exception ex) when(IsMulticastAddressInUse(ex))
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new MulticastAddressInUseException(newAddress, null, ex);
            }

            return newAddress;
        }

        private static (int First, int Last) GetMulticastAddressRange(string configType)
        {
            return configType.Trim().ToUpperInvariant() switch
            {
                TypeExec or TypeIkb or TypeDimmer220 or TypeDimmerCabinet => (1, 10),

                TypePu or TypePu6 or TypePuBW => (11, 20),

                TypeNetGate => (21, 30),

                _ => (31, 40)
            };
        }

        /// <summary>
        /// Адреса мультикаста устройств, подходящих текущему по пересечению индексов каналов.
        /// В MySQL адреса берутся одним запросом из представления: для PU это
        /// ListExecChannelsMulticastShot, для Exec это ListPuChannelsMulticastShot.
        /// Если представления нет или это SQLite, используется полный перебор устройств.
        /// </summary>
        public async Task<List<string>> GetMatchingMulticastAddressesAsync(long deviceId, CancellationToken ct = default)
        {
            var currentConfig = await LoadAsync(deviceId, ct);

            if(currentConfig == null)
                return new List<string>();

            var family = GetMulticastFamily(currentConfig);

            if(SupportsListUuid &&
               (family == MulticastDeviceFamily.Pu || family == MulticastDeviceFamily.Exec))
            {
                var indexes = GetMulticastChannelIndexes(currentConfig);

                if(indexes.Count == 0)
                    return new List<string>();

                string sql = family == MulticastDeviceFamily.Pu
                    ? ExecChannelsMulticastSql
                    : PuChannelsMulticastSql;

                try
                {
                    return await GetMulticastAddressesFromViewAsync(sql, indexes, ct);
                }
                catch(DbException ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"Представление мультикаста недоступно, полный перебор: {ex.Message}");
                }
            }

            return await GetMatchingMulticastAddressesScanAsync(deviceId, currentConfig, ct);
        }

        private const string ExecChannelsMulticastSql =
            @"SELECT IndexADLP_ExecChannel AS ChannelIndex,
                     multicastExecChannel  AS Address
              FROM ListExecChannelsMulticastShot";

        private const string PuChannelsMulticastSql =
            @"SELECT IndexADLP_PuChannel   AS ChannelIndex,
                     multicastPuChannel    AS Address
              FROM ListPuChannelsMulticastShot";

        private async Task<List<string>> GetMulticastAddressesFromViewAsync(
            string viewSql, IEnumerable<int> indexes, CancellationToken ct)
        {
            var indexList = indexes.Distinct().ToList();

            await using var db = CreateDbContext();

            var addresses = await db.Database
                .SqlQueryRaw<MulticastViewRow>(viewSql)
                .Where(x => indexList.Contains(x.ChannelIndex))
                .Select(x => x.Address)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return addresses
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x)
                .ToList();
        }

        private async Task<List<string>> GetMatchingMulticastAddressesScanAsync(
            long deviceId, DeviceConfigDtoBase currentConfig, CancellationToken ct)
        {
            var currentFamily = GetMulticastFamily(currentConfig);

            if(currentFamily != MulticastDeviceFamily.Pu &&
               currentFamily != MulticastDeviceFamily.Exec)
                return new List<string>();

            var currentIndexes = GetMulticastChannelIndexes(currentConfig);

            if(currentIndexes.Count == 0)
                return new List<string>();

            var headers = await GetAllHeadersAsync(ct);

            var result = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            foreach(var header in headers)
            {
                ct.ThrowIfCancellationRequested();

                if(header.Id == deviceId)
                    continue;

                var otherConfig = await LoadAsync(header.Id, ct);

                if(otherConfig == null)
                    continue;

                var otherFamily = GetMulticastFamily(otherConfig);

                bool validPair =
                    (currentFamily == MulticastDeviceFamily.Pu &&
                     otherFamily == MulticastDeviceFamily.Exec) ||
                    (currentFamily == MulticastDeviceFamily.Exec &&
                     otherFamily == MulticastDeviceFamily.Pu);

                if(!validPair)
                    continue;

                var otherIndexes = GetMulticastChannelIndexes(otherConfig);

                if(!currentIndexes.Overlaps(otherIndexes))
                    continue;

                var multicast = await GetMulticastSettingsAsync(
                    header.Id, ct);

                if(string.IsNullOrWhiteSpace(multicast.OwnAddress))
                    continue;

                result.Add(multicast.OwnAddress.Trim());
            }

            return result.OrderBy(x => x).ToList();
        }

        private enum MulticastDeviceFamily
        {
            Exec,
            Pu,
            NetGate
        }

        private static MulticastDeviceFamily? GetMulticastFamily(DeviceConfigDtoBase dto)
        {
            return dto switch
            {
                ExecConfigDto => MulticastDeviceFamily.Exec,

                PuConfigDtoBase => MulticastDeviceFamily.Pu,

                NetGateConfigDto => MulticastDeviceFamily.NetGate,

                _ => null
            };
        }

        private static HashSet<int> GetMulticastChannelIndexes(DeviceConfigDtoBase dto)
        {
            return dto switch
            {
                ExecConfigDto exec => new HashSet<int>(
                    exec.Channels?
                        .Where(x => x.GlobalIndex > 0)
                        .Select(x => x.GlobalIndex)
                    ?? Enumerable.Empty<int>()),

                PuConfigDtoBase pu => new HashSet<int>(
                    pu.Groups?
                        .Where(group => group.Channels != null)
                        .SelectMany(group => group.Channels)
                        .Where(index => index > 0)
                    ?? Enumerable.Empty<int>()),

                NetGateConfigDto gate => new HashSet<int>(
                    gate.Channels?
                        .Where(x => x.Index > 0)
                        .Select(x => x.Index)
                    ?? Enumerable.Empty<int>()),

                _ => new HashSet<int>()
            };
        }

        public async Task<long?> FindDeviceIdByListUuidAndBlockAsync(string? pkListUuid, int block, CancellationToken ct = default)
        {
            if(string.IsNullOrWhiteSpace(pkListUuid))
                return null;

            await using var db = CreateDbContext();

            return await db.Devices
                .AsNoTracking()
                .Where(x =>
                    x.PkListUuid == pkListUuid.Trim() &&
                    x.Block == block)
                .Select(x => (long?)x.Id)
                .SingleOrDefaultAsync(ct);
        }

        public async Task<long?> GetMulticastAddressOwnerAsync(string address, long currentDeviceId, CancellationToken ct = default)
        {
            await using var db = CreateDbContext();

            return await db.DeviceMulticastAddresses
                .Where(x =>
                    x.MultiCastAddress == address &&
                    x.DeviceId != currentDeviceId)
                .Select(x => (long?)x.DeviceId)
                .FirstOrDefaultAsync(ct);
        }

        public async Task<string> GetDatabaseDiagnosticsAsync(CancellationToken ct = default)
        {
            var sb = new StringBuilder();

            await using var db = CreateDbContext();

            sb.AppendLine($"Provider: {db.Database.ProviderName}");

            var migrationAssembly = typeof(AdlpDbContext).Assembly;

            sb.AppendLine($"Migration assembly: {migrationAssembly.GetName().Name}");
            sb.AppendLine($"Application directory: {AppContext.BaseDirectory}");

            try
            {
                var all = db.Database.GetMigrations();
                var applied = db.Database.GetAppliedMigrations();
                var pending = db.Database.GetPendingMigrations();

                sb.AppendLine();
                sb.AppendLine("=== ALL MIGRATIONS ===");

                foreach(var item in all)
                    sb.AppendLine(item);

                sb.AppendLine();
                sb.AppendLine("=== APPLIED MIGRATIONS ===");

                foreach(var item in applied)
                    sb.AppendLine(item);

                sb.AppendLine();
                sb.AppendLine("=== PENDING MIGRATIONS ===");

                foreach(var item in pending)
                    sb.AppendLine(item);

            }
            catch(Exception ex)
            {
                sb.AppendLine("Ошибка чтения истории миграций:");
                sb.AppendLine(ex.ToString());
            }

            return sb.ToString();
        }

        /// <summary>
        /// Возвращает идентификатор типа устройства из справочника taypeDevices.
        /// </summary>
        public async Task<int> GetTaypeDeviceIdAsync(string configType, CancellationToken ct = default)
        {
            if(!SupportsListUuid)
            {
                throw new NotSupportedException(
                    "Справочник taypeDevices доступен только в MySQL.");
            }

            if(string.IsNullOrWhiteSpace(configType))
            {
                throw new ArgumentException(
                    "Не указан тип конфигурации устройства.",
                    nameof(configType));
            }

            await using var db = CreateDbContext();

            var typeId = await TryResolveTypeDeviceIdAsync(
                db,
                configType.Trim(),
                ct).ConfigureAwait(false);

            return typeId ?? throw new InvalidOperationException(
                $"Для типа конфигурации '{configType}' " +
                "не найдено соответствие в таблице taypeDevices.");
        }

        /// <summary>
        /// Сохраняет выбранные SID и UUID в записи устройства.
        /// Проверяет существование UUID, его связь с SID и тип устройства.
        /// </summary>
        public async Task<long> SaveDeviceIdentityReferencesAsync(
            string configType,
            string deviceName,
            int block,
            string pkListSid,
            string pkListUuid,
            string? mac,
            string? ip,
            string? mask,
            string? gateway,
            CancellationToken ct = default)
        {
            if(!SupportsListUuid)
                throw new NotSupportedException(
                    "Сохранение ссылок SID/UUID доступно только для MySQL.");

            configType = configType.Trim().ToUpperInvariant();
            deviceName = deviceName.Trim();
            pkListSid = pkListSid.Trim();
            pkListUuid = pkListUuid.Trim();

            if(string.IsNullOrWhiteSpace(pkListSid))
                throw new ArgumentException("Не выбран SID.");

            if(string.IsNullOrWhiteSpace(pkListUuid))
                throw new ArgumentException("Не выбран UUID.");

            if(block < 1 || block > 255)
                throw new ArgumentOutOfRangeException(nameof(block));

            await using var db = CreateDbContext();

            await PrepareConnectionAsync(db, ct).ConfigureAwait(false);

            await using var tx = await db.Database
                .BeginTransactionAsync(ct)
                .ConfigureAwait(false);

            try
            {
                // Проверяем SID.
                if(!await db.ListSids.AnyAsync(
                        x => x.PkListSid == pkListSid, ct))
                {
                    throw new InvalidOperationException(
                        $"SID '{pkListSid}' отсутствует в listSID.");
                }

                // Проверяем тип устройства.
                int typeId = await TryResolveTypeDeviceIdAsync(
                    db, configType, ct).ConfigureAwait(false)
                    ?? throw new InvalidOperationException(
                        $"Для типа '{configType}' нет соответствия в taypeDevices.");

                // Проверяем UUID и его связь с SID.
                var uuid = await db.ListUuids
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        x => x.PkListUuid == pkListUuid, ct)
                    .ConfigureAwait(false)
                    ?? throw new InvalidOperationException(
                        $"UUID '{pkListUuid}' отсутствует в listUUID.");

                if(!string.Equals(
                        uuid.FkListSid.Trim(),
                        pkListSid,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "Выбранный UUID относится к другому SID.");
                }

                if(uuid.FkTypeDevices != typeId)
                {
                    throw new InvalidOperationException(
                        "Тип выбранного UUID не соответствует типу устройства.");
                }

                // Ищем существующую запись по UUID и номеру блока.
                var matches = await db.Devices
                    .Where(x =>
                        x.PkListUuid == pkListUuid &&
                        x.Block == block &&
                        x.ConfigType == configType)
                    .Take(2)
                    .ToListAsync(ct)
                    .ConfigureAwait(false);

                if(matches.Count > 1)
                    throw new InvalidOperationException(
                        "Найдено несколько записей устройства с этим UUID и блоком.");

                DeviceEntity? device = matches.SingleOrDefault();

                // Если UUID ещё не привязан к записи, ищем по MAC.
                if(device == null && !string.IsNullOrWhiteSpace(mac))
                {
                    matches = await db.Devices
                        .Where(x =>
                            x.Mac == mac.Trim() &&
                            x.Block == block &&
                            x.ConfigType == configType)
                        .Take(2)
                        .ToListAsync(ct)
                        .ConfigureAwait(false);

                    if(matches.Count > 1)
                        throw new InvalidOperationException(
                            "Найдено несколько устройств с указанным MAC и блоком.");

                    device = matches.SingleOrDefault();
                }

                // Последний вариант поиска — IP.
                if(device == null && !string.IsNullOrWhiteSpace(ip))
                {
                    matches = await db.Devices
                        .Where(x =>
                            x.Ip == ip.Trim() &&
                            x.Block == block &&
                            x.ConfigType == configType)
                        .Take(2)
                        .ToListAsync(ct)
                        .ConfigureAwait(false);

                    if(matches.Count > 1)
                        throw new InvalidOperationException(
                            "Найдено несколько устройств с указанным IP и блоком.");

                    device = matches.SingleOrDefault();
                }

                // Если записи нет, создаём новую.
                if(device == null)
                {
                    device = new DeviceEntity
                    {
                        Name = deviceName,
                        DeviceType = deviceName,
                        ConfigType = configType,
                        Block = block,
                        Mac = mac?.Trim() ?? string.Empty,
                        Ip = ip?.Trim() ?? string.Empty,
                        Mask = mask?.Trim() ?? string.Empty,
                        Gateway = gateway?.Trim() ?? string.Empty
                    };

                    db.Devices.Add(device);
                }

                // Обновляем ссылки на справочники.
                device.PkListSid = pkListSid;
                device.PkListUuid = pkListUuid;

                device.ConfigType = configType;
                device.DeviceType = deviceName;
                device.Block = block;

                if(!string.IsNullOrWhiteSpace(mac))
                    device.Mac = mac.Trim();

                if(!string.IsNullOrWhiteSpace(ip))
                    device.Ip = ip.Trim();

                if(!string.IsNullOrWhiteSpace(mask))
                    device.Mask = mask.Trim();

                if(!string.IsNullOrWhiteSpace(gateway))
                    device.Gateway = gateway.Trim();

                if(string.IsNullOrWhiteSpace(device.Name))
                    device.Name = deviceName;

                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                await tx.CommitAsync(ct).ConfigureAwait(false);

                return device.Id;
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None)
                    .ConfigureAwait(false);
                throw;
            }
        }
    }
}