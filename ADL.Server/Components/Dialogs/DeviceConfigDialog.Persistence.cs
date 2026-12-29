using AdlpLib.Configuration.Application;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;
using ADL.Server.Services;
using System.Globalization;

namespace ADL.Server.Components.Dialogs;

/// <summary>
/// Подготовка и сохранение полной конфигурации устройства в БД.
/// </summary>
public partial class DeviceConfigDialog
{
    /// <summary>
    /// Создаёт DTO конкретного типа из текущих данных диалога.
    /// В DTO отдельно сохраняются физический UUID и ссылки listSID/listUUID.
    /// </summary>
    private DeviceConfigDtoBase BuildCurrentDatabaseDto()
    {
        var type = DeviceConfigFileService.NormalizeDeviceType(Device.Type);
        var block = _exec?.Block
            ?? _control?.Block
            ?? _netGate?.Block
            ?? Device.Block;

        if (block <= 0)
            block = Math.Max(1, Device.Block);

        DeviceConfigDtoBase dto = type switch
        {
            "IKB" when _exec is not null => CopyExecDto(new IkbConfigDto(), _exec),
            "EXEC" when _exec is not null => CopyExecDto(new ExecConfigDto(), _exec),
            "DIM220" when _exec is not null => CopyExecDto(new Dimmer220ConfigDto(), _exec),
            "DIMCABINET" when _exec is not null => CopyExecDto(new DimmerCabinetConfigDto(), _exec),

            "PU6" when _control is not null => CopyPuDto(new Pu6ConfigDto(), _control),
            "PUBW" when _control is not null => CopyPuDto(new PuBWConfigDto(), _control),
            "PU" when _control is not null => CopyPuDto(new PuColorConfigDto(), _control),

            "NETGATE" when _netGate is not null => _netGate,

            _ => throw new InvalidOperationException(
                $"Для типа '{Device.Type}' нет загруженной конфигурации для сохранения в БД.")
        };

        Guid? uuid = ResolveDatabaseUuid();

        dto.Name = !string.IsNullOrWhiteSpace(dto.Name)
            ? dto.Name
            : $"{Device.Type} {Device.Address}".Trim();
        dto.PkListSid = NormalizeKey(_selectedPkListSid);
        dto.PkListUuid = NormalizeKey(_selectedPkListUuid);
        dto.Mac = _deviceParameters.Mac?.Trim() ?? string.Empty;
        dto.Ip = !string.IsNullOrWhiteSpace(_deviceParameters.Ip)
            ? _deviceParameters.Ip.Trim()
            : Device.Address;
        dto.Mask = _deviceParameters.Mask?.Trim() ?? string.Empty;
        dto.Gateway = _deviceParameters.Gateway?.Trim() ?? string.Empty;
        dto.Block = block;
        dto.Uuid = uuid;

        return dto;
    }

    /// <summary>
    /// Для записи в БД использует назначенный UUID из listUUID.
    /// Если назначение отсутствует (например, SQLite), сохраняет физический UUID устройства.
    /// </summary>
    private Guid? ResolveDatabaseUuid()
    {
        if (!string.IsNullOrWhiteSpace(_selectedPkListUuid))
        {
            if (!Guid.TryParse(_selectedPkListUuid.Trim(), out var selectedUuid))
            {
                throw new InvalidOperationException(
                    $"Выбранный UUID '{_selectedPkListUuid}' не является корректным GUID.");
            }

            return selectedUuid;
        }

        if (Guid.TryParse(_deviceParameters.Uuid, out var physicalUuid))
            return physicalUuid;

        return Device.Uuid == Guid.Empty ? null : Device.Uuid;
    }

    /// <summary>Копирует конфигурацию EXEC/IKB в соответствующий DTO.</summary>
    private static TExec CopyExecDto<TExec>(TExec dto, LiveExecConfig source)
        where TExec : ExecConfigDto
    {
        dto.BaseChannel = source.GetBaseChannel().ToString(CultureInfo.InvariantCulture);
        dto.Channels = source.Channels?.ToList() ?? new List<LiveChannelCfg>();
        dto.Streams = source.Streams?.ToList() ?? new List<LiveStreamCfg>();

        if(dto is Dimmer220ConfigDto dimmer)
        {
            dimmer.CoreVersion = source.CoreVersion;
            dimmer.DeviceName = source.DeviceName;
            dimmer.ConfigurationState = source.ConfigurationState;
            dimmer.FirmwareRequestFlag = source.FirmwareRequestFlag;
            dimmer.DeviceBlock = source.DeviceBlock;
            dimmer.TargetTemperature = source.TargetTemperature;
            dimmer.ArtnetNet2Enabled = source.ArtnetNet2Enabled;
            dimmer.ArtnetNet10Enabled = source.ArtnetNet10Enabled;
            dimmer.ArtnetNet2Address = source.ArtnetNet2Address;
            dimmer.ArtnetNet2Netmask = source.ArtnetNet2Netmask;
            dimmer.ArtnetNet10Address = source.ArtnetNet10Address;
            dimmer.ArtnetNet10Netmask = source.ArtnetNet10Netmask;
            dimmer.StatusTransport = source.StatusTransport;
            dimmer.StatusMulticastAddress = source.StatusMulticastAddress;
            dimmer.IgmpAddresses = source.IgmpAddresses?.ToList() ?? new();
        }

        return dto;
    }

    /// <summary>Копирует конфигурацию ПУ в соответствующий DTO.</summary>
    private static TPu CopyPuDto<TPu>(TPu dto, LiveControlConfig source)
        where TPu : PuConfigDtoBase
    {
        dto.Priority = source.Priority;
        dto.PictureSwitchTime = source.PictureSwitchTime;
        dto.PageCount = source.PageCount;
        dto.SwapX = source.SwapX;
        dto.SwapY = source.SwapY;
        dto.Brightness = source.Brightness;
        dto.BrightnessSleep = source.BrightnessSleep;
        dto.SleepTimeout = source.SleepTimeout;
        dto.Channels = source.Channels?.ToList() ?? new List<LiveControlChannelCfg>();
        dto.Groups = source.Groups?.ToList() ?? new List<LiveControlGroupCfg>();
        dto.Pictures = source.Pictures?.ToList() ?? new List<LiveControlPictureCfg>();
        dto.Buttons = source.Buttons?.ToList() ?? new List<LiveControlButtonCfg>();
        return dto;
    }

    /// <summary>
    /// Проверяет выбранные ссылки на справочники до отправки изменений на физическое устройство.
    /// В SQLite таблицы listSID/listUUID не используются.
    /// </summary>
    private async Task ValidateDatabaseIdentityAsync(DeviceConfigDtoBase dto)
    {
        if (!ConfigRepository.SupportsListUuid)
            return;

        if (string.IsNullOrWhiteSpace(dto.PkListSid))
            throw new InvalidOperationException(
                "Не выбран SID из справочника listSID.");

        if (string.IsNullOrWhiteSpace(dto.PkListUuid))
            throw new InvalidOperationException(
                "Не выбран UUID из справочника listUUID.");

        if (!await ConfigRepository.ListSidExistsAsync(dto.PkListSid))
            throw new InvalidOperationException(
                $"SID '{dto.PkListSid}' отсутствует в listSID.");

        var configType = DeviceConfigRepository.ConfigTypeOf(dto);
        var uuids = await ConfigRepository.GetListUuidsAsync(
            dto.PkListSid,
            configType);

        if (!uuids.Any(x => string.Equals(
                x.PkListUuid?.Trim(),
                dto.PkListUuid,
                StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                $"UUID '{dto.PkListUuid}' не найден для SID '{dto.PkListSid}' " +
                $"и типа '{configType}'.");
        }
    }

    /// <summary>
    /// Находит существующую запись БД по PKlistUUID, затем по MAC или IP.
    /// Сохраняет её Id и Name, чтобы повторная запись обновляла существующую конфигурацию.
    /// </summary>
    private async Task PrepareExistingDatabaseRecordAsync(DeviceConfigDtoBase dto)
    {
        var configType = DeviceConfigRepository.ConfigTypeOf(dto);
        long? existingId = null;

        if (!string.IsNullOrWhiteSpace(dto.PkListUuid))
        {
            existingId = await ConfigRepository.FindDeviceIdByListUuidAndBlockAsync(
                dto.PkListUuid,
                dto.Block);
        }

        if (!existingId.HasValue)
        {
            var headers = await ConfigRepository.GetAllHeadersAsync();
            var sameTypeAndBlock = headers.Where(x =>
                x.Block == dto.Block &&
                string.Equals(x.ConfigType, configType, StringComparison.OrdinalIgnoreCase));

            List<DeviceHeader> matches = new();

            if (!string.IsNullOrWhiteSpace(dto.Mac))
            {
                matches = sameTypeAndBlock
                    .Where(x => string.Equals(
                        x.Mac?.Trim(), dto.Mac,
                        StringComparison.OrdinalIgnoreCase))
                    .Take(2)
                    .ToList();
            }

            if (matches.Count == 0 && !string.IsNullOrWhiteSpace(dto.Ip))
            {
                matches = sameTypeAndBlock
                    .Where(x => string.Equals(
                        x.Ip?.Trim(), dto.Ip,
                        StringComparison.OrdinalIgnoreCase))
                    .Take(2)
                    .ToList();
            }

            if (matches.Count > 1)
                throw new InvalidOperationException(
                    "В БД найдено несколько устройств с такими MAC/IP, типом и блоком. " +
                    "Нельзя безопасно определить запись для обновления.");

            if (matches.Count == 1)
                existingId = matches[0].Id;
        }

        if (existingId.HasValue)
        {
            var existing = await ConfigRepository.LoadAsync(existingId.Value);
            if (existing is not null)
            {
                var existingType = DeviceConfigRepository.ConfigTypeOf(existing);
                if (!string.Equals(existingType, configType, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Найденная запись БД имеет тип {existingType}, " +
                        $"а сохраняемая конфигурация имеет тип {configType}.");
                }

                dto.Id = existingId.Value;
                if (!string.IsNullOrWhiteSpace(existing.Name))
                    dto.Name = existing.Name;
            }
        }
    }

    /// <summary>Формирует параметры для физического устройства с учётом выбора из справочников.</summary>
    private DeviceParameters BuildDeviceParametersForWrite(DeviceConfigDtoBase dto)
    {
        return new DeviceParameters
        {
            // WinForms использовал PKlistSID как SystemId устройства.
            Sid = !string.IsNullOrWhiteSpace(dto.PkListSid)
                ? dto.PkListSid
                : _deviceParameters.Sid,

            // WinForms записывал PKlistUUID в DeviceUUID и одновременно в DTO.Uuid.
            Uuid = !string.IsNullOrWhiteSpace(dto.PkListUuid)
                ? dto.PkListUuid
                : dto.Uuid?.ToString("D") ?? _deviceParameters.Uuid,

            Mac = dto.Mac,
            Ip = dto.Ip,
            Mask = dto.Mask,
            Gateway = dto.Gateway
        };
    }

    private static string? NormalizeKey(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
