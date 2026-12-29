
using AdlpLib.Configuration.Application;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ADL.Server.Services;

/// <summary>
/// Результат экспорта конфигурации.
/// </summary>
public sealed record DeviceConfigFileExport(
    string FileName,
    string Json);

/// <summary>
/// Сериализация, десериализация и экспорт файлов конфигураций ADL.
/// Формат содержимого — JSON с полиморфным полем configType.
/// </summary>
public sealed class DeviceConfigFileService
{
    private readonly AdlRuntimeService _runtime;
    private readonly DeviceConfigRepository _repository;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public DeviceConfigFileService(
        AdlRuntimeService runtime,
        DeviceConfigRepository repository)
    {
        _runtime = runtime;
        _repository = repository;
    }

    /// <summary>
    /// Десериализует файл в конкретный тип DeviceConfigDtoBase.
    /// </summary>
    public static DeviceConfigDtoBase Deserialize(string json)
    {
        if(string.IsNullOrWhiteSpace(json))
            throw new InvalidOperationException("Файл пуст.");

        return JsonSerializer.Deserialize<DeviceConfigDtoBase>(
                   json,
                   JsonOptions)
               ?? throw new InvalidOperationException(
                   "Не удалось прочитать конфигурацию.");
    }

    /// <summary>
    /// Сериализует DTO с сохранением configType.
    /// </summary>
    public static string Serialize(DeviceConfigDtoBase config)
    {
        return JsonSerializer.Serialize<DeviceConfigDtoBase>(
            config,
            JsonOptions);
    }

    /// <summary>
    /// Возвращает расширение файла в зависимости от конкретного DTO.
    /// Производные классы проверяются раньше базовых.
    /// </summary>
    public static string GetExtension(DeviceConfigDtoBase config)
    {
        return config switch
        {
            Pu6ConfigDto => ".pu6",
            PuBWConfigDto => ".pubw",
            PuColorConfigDto => ".pu",

            IkbConfigDto => ".ikb",
            Dimmer220ConfigDto => ".dim220",
            DimmerCabinetConfigDto => ".dimcabinet",
            NetGateConfigDto => ".netgate",
            ExecConfigDto => ".exec",

            _ => throw new NotSupportedException(
                $"Экспорт типа {config.GetType().Name} не поддерживается.")
        };
    }

    /// <summary>
    /// Проверяет соответствие загружаемого DTO типу устройства.
    /// </summary>
    public static bool IsCompatible(
        string deviceType,
        DeviceConfigDtoBase config)
    {
        return NormalizeDeviceType(deviceType) ==
               GetConfigTypeCode(config);
    }

    /// <summary>
    /// Нормализация названия типа устройства.
    /// </summary>
    public static string NormalizeDeviceType(string? deviceType)
    {
        var type = new string(
            (deviceType ?? string.Empty)
                .Where(char.IsLetterOrDigit)
                .ToArray())
            .ToUpperInvariant();

        return type switch
        {
            "PU24" => "PUBW",
            "PUBW" => "PUBW",

            "PU24C" => "PU",
            "PUCOLOR" => "PU",

            "IKB24" => "IKB",

            "DIMMER220" => "DIM220",
            "DIMMERCABINET" => "DIMCABINET",

            "NETGATE" => "NETGATE",

            _ => type
        };
    }

    /// <summary>
    /// Получает идентификатор типа из конкретного DTO.
    /// </summary>
    private static string GetConfigTypeCode(
        DeviceConfigDtoBase config)
    {
        return config switch
        {
            Pu6ConfigDto => "PU6",
            PuBWConfigDto => "PUBW",
            PuColorConfigDto => "PU",

            IkbConfigDto => "IKB",
            Dimmer220ConfigDto => "DIM220",
            DimmerCabinetConfigDto => "DIMCABINET",
            NetGateConfigDto => "NETGATE",
            ExecConfigDto => "EXEC",

            _ => throw new NotSupportedException(
                $"Неизвестный тип конфигурации: {config.GetType().Name}")
        };
    }

    /// <summary>
    /// Экспортирует актуальную конфигурацию устройства в файл.
    /// Для поддерживаемых типов сначала выполняется чтение с устройства.
    /// При недоступности сетевого чтения используется сохранённая конфигурация БД.
    /// </summary>
    public async Task<DeviceConfigFileExport> ExportAsync(
        DeviceSnapshot device,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);

        var deviceType = NormalizeDeviceType(device.Type);

        var parameterResult = await _runtime.ReadDeviceParametersAsync(
            device.Address,
            device.Port,
            cancellationToken);

        var parameters = parameterResult.Parameters ??
            new DeviceParameters
            {
                Sid = device.SystemId.ToString("X8"),
                Uuid = device.Uuid == Guid.Empty
                    ? string.Empty
                    : device.Uuid.ToString(),
                Ip = device.Address
            };

        DeviceConfigDtoBase? config = null;
        string? readError = null;

        switch(deviceType)
        {
            case "IKB":
            case "DIM220":
            case "DIMCABINET":
            case "EXEC":
                {
                    var result = await _runtime.ReadExecConfigAsync(
                        device.Address,
                        device.Port,
                        device.Channels > 0
                            ? device.Channels
                            : LiveConfigDefaults.ChannelsPerBlock,
                        2,
                        cancellationToken,
                        useDim220Profile: deviceType == "DIM220");

                    readError = result.Error;

                    if(result.Config != null)
                    {
                        config = BuildExecDto(
                            device,
                            result.Config,
                            parameters);
                    }

                    break;
                }

            case "PU":
            case "PU6":
            case "PUBW":
                {
                    var result = await _runtime.ReadControlConfigAsync(
                        device.Address,
                        device.Port,
                        cancellationToken);

                    readError = result.Error;

                    if(result.Config != null)
                    {
                        config = BuildPuDto(
                            device,
                            result.Config,
                            parameters);
                    }

                    break;
                }

            // NETGATE пока экспортируется из сохранённой конфигурации БД.
            case "NETGATE":
                break;

            default:
                throw new NotSupportedException(
                    $"Экспорт устройства типа «{device.Type}» не поддерживается.");
        }

        // Если устройство не ответило, пытаемся найти сохранённую конфигурацию.
        if(config == null)
        {
            config = await LoadSavedConfigurationAsync(
                device,
                parameters,
                cancellationToken);
        }

        if(config == null)
        {
            throw new InvalidOperationException(
                $"Не удалось получить конфигурацию {device.Type}. " +
                (readError ?? parameterResult.Error ??
                 "Сохранённая конфигурация в БД также не найдена."));
        }

        var extension = GetExtension(config);
        var configType = GetConfigTypeCode(config).ToLowerInvariant();

        var fileName =
            $"{configType}_B{config.Block}_{DateTime.Now:yyyyMMdd_HHmmss}{extension}";

        return new DeviceConfigFileExport(
            fileName,
            Serialize(config));
    }

    /// <summary>
    /// Создаёт DTO исполнительного устройства.
    /// </summary>
    private static DeviceConfigDtoBase BuildExecDto(
        DeviceSnapshot device,
        LiveExecConfig source,
        DeviceParameters parameters)
    {
        ExecConfigDto result = NormalizeDeviceType(device.Type) switch
        {
            "IKB" => new IkbConfigDto(),
            "DIM220" => new Dimmer220ConfigDto(),
            "DIMCABINET" => new DimmerCabinetConfigDto(),
            _ => new ExecConfigDto()
        };

        FillCommon(result, device, parameters, source.Block);

        result.BaseChannel = source.GetBaseChannel().ToString(
            CultureInfo.InvariantCulture);

        result.Channels = source.Channels?.ToList() ?? new();
        result.Streams = source.Streams?.ToList() ?? new();

        if(result is Dimmer220ConfigDto dimmer)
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

        return result;
    }

    /// <summary>
    /// Создаёт DTO управляющего устройства.
    /// </summary>
    private static DeviceConfigDtoBase BuildPuDto(
        DeviceSnapshot device,
        LiveControlConfig source,
        DeviceParameters parameters)
    {
        PuConfigDtoBase result = NormalizeDeviceType(device.Type) switch
        {
            "PU6" => new Pu6ConfigDto(),
            "PUBW" => new PuBWConfigDto(),
            _ => new PuColorConfigDto()
        };

        FillCommon(result, device, parameters, source.Block);

        result.Priority = source.Priority;
        result.PictureSwitchTime = source.PictureSwitchTime;
        result.PageCount = source.PageCount;
        result.SwapX = source.SwapX;
        result.SwapY = source.SwapY;
        result.Brightness = source.Brightness;
        result.BrightnessSleep = source.BrightnessSleep;
        result.SleepTimeout = source.SleepTimeout;

        result.Channels = source.Channels?.ToList() ?? new();
        result.Groups = source.Groups?.ToList() ?? new();
        result.Pictures = source.Pictures?.ToList() ?? new();
        result.Buttons = source.Buttons?.ToList() ?? new();

        return result;
    }

    /// <summary>
    /// Заполняет общие параметры DTO.
    /// </summary>
    private static void FillCommon(
        DeviceConfigDtoBase target,
        DeviceSnapshot device,
        DeviceParameters parameters,
        int block)
    {
        target.Name = device.Type;

        target.PkListSid = string.IsNullOrWhiteSpace(parameters.Sid)
            ? device.SystemId.ToString("X8")
            : parameters.Sid;

        target.Mac = parameters.Mac ?? string.Empty;

        target.Ip = string.IsNullOrWhiteSpace(parameters.Ip)
            ? device.Address
            : parameters.Ip;

        target.Mask = parameters.Mask ?? string.Empty;
        target.Gateway = parameters.Gateway ?? string.Empty;

        target.Block = block > 0 ? block : device.Block;

        target.Uuid =
            Guid.TryParse(parameters.Uuid, out var uuid)
                ? uuid
                : device.Uuid == Guid.Empty
                    ? null
                    : device.Uuid;
    }

    /// <summary>
    /// Поиск сохранённой конфигурации устройства в БД.
    /// В первую очередь выполняется поиск по UUID и блоку,
    /// затем по MAC или IP, типу конфигурации и блоку.
    /// </summary>
    private async Task<DeviceConfigDtoBase?> LoadSavedConfigurationAsync(
        DeviceSnapshot device,
        DeviceParameters parameters,
        CancellationToken cancellationToken)
    {
        var uuidCandidates = new[]
        {
            parameters.Uuid,
            device.Uuid == Guid.Empty ? null : device.Uuid.ToString()
        }
        .Where(x => !string.IsNullOrWhiteSpace(x))
        .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach(var uuid in uuidCandidates)
        {
            var id = await _repository.FindDeviceIdByListUuidAndBlockAsync(
                uuid,
                device.Block,
                cancellationToken);

            if(id.HasValue)
            {
                return await _repository.LoadAsync(
                    id.Value,
                    cancellationToken);
            }
        }

        var configType = NormalizeDeviceType(device.Type);

        var headers = await _repository.GetAllHeadersAsync(
            cancellationToken);

        var candidates = headers
            .Where(x =>
                x.Block == device.Block &&
                string.Equals(
                    x.ConfigType,
                    configType,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();

        if(!string.IsNullOrWhiteSpace(parameters.Mac))
        {
            var byMac = candidates
                .Where(x => string.Equals(
                    x.Mac?.Trim(),
                    parameters.Mac.Trim(),
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

            if(byMac.Count > 1)
                throw new InvalidOperationException(
                    $"Найдено несколько конфигураций с MAC {parameters.Mac}.");

            if(byMac.Count == 1)
            {
                return await _repository.LoadAsync(
                    byMac[0].Id,
                    cancellationToken);
            }
        }

        var ip = string.IsNullOrWhiteSpace(parameters.Ip)
            ? device.Address
            : parameters.Ip;

        var byIp = candidates
            .Where(x => string.Equals(
                x.Ip?.Trim(),
                ip,
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        if(byIp.Count > 1)
            throw new InvalidOperationException(
                $"Найдено несколько сохранённых конфигураций с IP {ip}.");

        if(byIp.Count == 1)
        {
            return await _repository.LoadAsync(
                byIp[0].Id,
                cancellationToken);
        }

        return null;
    }
}
