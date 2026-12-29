using ADL.Server.Authorization;
using ADL.Server.Services;
using AdlpLib.Configuration.Application;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using MudBlazor;
using System.Text;

namespace ADL.Server.Components.Dialogs;

/// <summary>
/// Диалог просмотра, изменения, импорта и записи конфигурации устройства.
/// </summary>
public partial class DeviceConfigDialog
{
    private const long MaxImportSize = 5 * 1024 * 1024;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter]
    public DeviceSnapshot Device { get; set; } = default!;

    private LiveExecConfig? _exec;
    private LiveControlConfig? _control;
    private NetGateConfigDto? _netGate;

    private DeviceParameters _deviceParameters = new();

    /// <summary>
    /// Репозиторий сохранения идентификаторов устройства в БД.
    /// </summary>
    [Inject]
    private DeviceConfigRepository ConfigRepository { get; set; } = default!;

    private bool _loading = true;
    private bool _saving;
    private bool _importing;

    private bool _parametersLoading;
    private bool _parametersSaving;
    private bool _firmwareRequesting;

    private bool _canEditConfig;
    private bool _canWriteConfig;
    private bool _canImportConfig;

    private string? _error;
    private string? _parametersError;
    private string? _importError;
    private string? _importInfo;
    private string? _dimmerActionInfo;

    /// <summary>
    /// Первоначальное чтение конфигурации и определение разрешений.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        try
        {
            _canEditConfig = await PermissionGate.IsAllowedAsync(
                AdlPermissions.ConfigEdit);

            _canWriteConfig = await PermissionGate.IsAllowedAsync(
                AdlPermissions.ConfigWriteDevice);

            _canImportConfig =
                _canEditConfig &&
                await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigImport);

            if(!await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigView))
            {
                _error = "Недостаточно прав для чтения конфигурации.";
                return;
            }

            var type = Device.Type ?? string.Empty;

            var normalizedType =
                DeviceConfigFileService.NormalizeDeviceType(type);

            var supportsLiveConfiguration =
                normalizedType is "IKB" or "DIM220" or "DIMCABINET" or "EXEC" or
                    "PU" or "PU6" or "PUBW" or "NETGATE";

            // Сначала читаем общие параметры устройства (IP, MASK, GATEWAY,
            // MAC, UUID и SID), затем — профиль конкретного типа.
            if(supportsLiveConfiguration)
                await ReadDeviceParameters();

            if(normalizedType is "IKB" or "DIM220" or "DIMCABINET" or "EXEC")
            {
                var result = await Runtime.ReadExecConfigAsync(
                    Device.Address,
                    Device.Port,
                    Device.Channels > 0
                        ? Device.Channels
                        : LiveConfigDefaults.ChannelsPerBlock,
                    2,
                    useDim220Profile: normalizedType == "DIM220");

                _exec = result.Config;
                _error = result.Error;
            }
            else if(normalizedType is "PU" or "PU6" or "PUBW")
            {
                var result = await Runtime.ReadControlConfigAsync(
                    Device.Address,
                    Device.Port);

                _control = result.Config;
                _error = result.Error;
            }
            else if(normalizedType == "NETGATE")
            {
                _error =
                    "NETGATE поддерживает импорт из файла, " +
                    "но сетевое чтение конфигурации пока не подключено.";
            }
            else
            {
                _error =
                    $"Тип устройства «{type}» пока не поддерживается.";
            }

        }
        catch(Exception ex)
        {
            _error = ex.GetBaseException().Message;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// Чтение общих параметров устройства.
    /// </summary>
    private async Task ReadDeviceParameters()
    {
        _parametersLoading = true;
        _parametersError = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigView))
            {
                _parametersError =
                    "Недостаточно прав для чтения параметров.";

                return;
            }

            var result = await Runtime.ReadDeviceParametersAsync(
                Device.Address,
                Device.Port);

            if(result.Parameters != null)
                _deviceParameters = result.Parameters;

            _parametersError = result.Error;
        }
        catch(Exception ex)
        {
            _parametersError = ex.GetBaseException().Message;
        }
        finally
        {
            _parametersLoading = false;
        }
    }

    /// <summary>
    /// Импортирует конфигурацию из выбранного файла.
    /// Поддерживает все типы DeviceConfigDtoBase.
    /// </summary>
    private async Task ImportConfigurationAsync(
        InputFileChangeEventArgs args)
    {
        if(_importing)
            return;

        _importing = true;
        _importError = null;
        _importInfo = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigImport))
            {
                throw new InvalidOperationException(
                    "Недостаточно прав для импорта конфигурации.");
            }

            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigEdit))
            {
                throw new InvalidOperationException("Недостаточно прав для заполнения конфигурации.");
            }

            var file = args.File;
            var actualExtension = Path.GetExtension(file.Name);

            var expectedExtension = GetDeviceImportExtension();

            var isJson = actualExtension.Equals(".json", StringComparison.OrdinalIgnoreCase);

            var isDeviceFile = expectedExtension is not null &&
                actualExtension.Equals(
                    expectedExtension,
                    StringComparison.OrdinalIgnoreCase);

            if(!isJson && !isDeviceFile)
            {
                _importError = expectedExtension is null
                    ? $"Для устройства «{Device.Type}» разрешён только формат JSON."
                    : $"Для устройства «{Device.Type}» разрешены только форматы JSON и {expectedExtension}.";

                return;
            }

            string json;

            using(var stream = file.OpenReadStream(MaxImportSize))
            using(var reader = new StreamReader(
                       stream,
                       Encoding.UTF8,
                       detectEncodingFromByteOrderMarks: true))
            {
                json = await reader.ReadToEndAsync();
            }

            // Полиморфная десериализация через configType.
            var config = DeviceConfigFileService.Deserialize(json);

            // Проверяем совместимость с выбранным устройством.
            if(!DeviceConfigFileService.IsCompatible(
                    Device.Type,
                    config))
            {
                throw new InvalidOperationException(
                    $"Тип конфигурации в файле не соответствует " +
                    $"устройству {Device.Type}. " +
                    $"Файл содержит {config.GetType().Name}.");
            }

            // JSON оставляем для совместимости со старыми файлами WinForms.
            if(actualExtension != ".json" &&
                actualExtension != expectedExtension)
            {
                throw new InvalidOperationException($"Для этой конфигурации ожидается файл " + $"{expectedExtension}, получен {actualExtension}.");
            }

            ApplyImportedConfiguration(config);

            _error = null;
            _importError = null;
            _parametersError = null;

            _importInfo = $"Конфигурация успешно загружена из файла {file.Name}.";
        }
        catch(Exception ex)
        {
            _importError = ex.GetBaseException().Message;
        }
        finally
        {
            _importing = false;
        }
    }

    /// <summary>
    /// Возвращает расширение файла конфигурации для текущего типа устройства.
    /// </summary>
    private string? GetDeviceImportExtension()
    {
        var type = new string((Device.Type ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        return type switch
        {
            "PU6" => ".pu6",

            "PUBW" or "PU24" or "PU24BW" or "PUBLACKANDWHITE" => ".pubw",

            "PU" or "PUCOLOR" or "PU24C" => ".pu",

            "IKB" or "IKB24" => ".ikb",

            "EXEC" => ".exec",

            "DIM220" or "DIMMER220" => ".dim220",

            "DIMCABINET" or "DIMMERCABINET" => ".dimcabinet",

            "NETGATE" => ".netgate",

            _ => null
        };
    }

    /// <summary>
    /// Возвращает список допустимых расширений для HTML-фильтра выбора файла.
    /// </summary>
    private string GetImportAcceptAttribute()
    {
        var extension = GetDeviceImportExtension();

        return extension is null ? ".json" : $".json,{extension}";
    }

    /// <summary>
    /// Открывает системный диалог выбора файла конфигурации.
    /// </summary>
    private async Task OpenImportPicker()
    {
        if(!_canImportConfig || _loading || _saving || _importing)
            return;

        try
        {
            await JS.InvokeVoidAsync("adlDownload.openFilePicker", "device-config-file-input");
        }
        catch(Exception ex)
        {
            _importError = $"Не удалось открыть выбор файла: {ex.Message}";
        }
    }

    /// <summary>
    /// Переносит импортированные данные DTO в модели полей диалога.
    /// </summary>
    private void ApplyImportedConfiguration(
        DeviceConfigDtoBase config)
    {
        _exec = null;
        _control = null;
        _netGate = null;

        switch(config)
        {
            case Dimmer220ConfigDto dimmer:
                {
                    _exec = new LiveExecConfig
                    {
                        Block = dimmer.Block > 0 ? dimmer.Block : Math.Max(1, Device.Block),
                        StartChannel = int.TryParse(dimmer.BaseChannel, out var startChannel)
                            ? startChannel
                            : 0,
                        CoreVersion = dimmer.CoreVersion,
                        DeviceName = dimmer.DeviceName,
                        ConfigurationState = dimmer.ConfigurationState,
                        FirmwareRequestFlag = dimmer.FirmwareRequestFlag,
                        DeviceBlock = dimmer.DeviceBlock,
                        TargetTemperature = dimmer.TargetTemperature,
                        ArtnetNet2Enabled = dimmer.ArtnetNet2Enabled,
                        ArtnetNet10Enabled = dimmer.ArtnetNet10Enabled,
                        ArtnetNet2Address = dimmer.ArtnetNet2Address,
                        ArtnetNet2Netmask = dimmer.ArtnetNet2Netmask,
                        ArtnetNet10Address = dimmer.ArtnetNet10Address,
                        ArtnetNet10Netmask = dimmer.ArtnetNet10Netmask,
                        StatusTransport = dimmer.StatusTransport,
                        StatusMulticastAddress = dimmer.StatusMulticastAddress,
                        IgmpAddresses = dimmer.IgmpAddresses?.ToList() ?? new(),
                        Channels = dimmer.Channels?.ToList() ?? new(),
                        Streams = dimmer.Streams?.ToList() ?? new()
                    };

                    UpdateExecBlock();
                    break;
                }

            case ExecConfigDto exec:
                {
                    _exec = new LiveExecConfig
                    {
                        Block = exec.Block > 0 ? exec.Block : Math.Max(1, Device.Block),

                        Channels = exec.Channels?.ToList() ?? new(),
                        Streams = exec.Streams?.ToList() ?? new()
                    };

                    UpdateExecBlock();
                    break;
                }

            case PuConfigDtoBase pu:
                {
                    _control = new LiveControlConfig
                    {
                        Block = pu.Block > 0 ? pu.Block : Math.Max(1, Device.Block),

                        Priority = pu.Priority,
                        PictureSwitchTime = pu.PictureSwitchTime,
                        PageCount = pu.PageCount,
                        SwapX = pu.SwapX,
                        SwapY = pu.SwapY,
                        Brightness = pu.Brightness,
                        BrightnessSleep = pu.BrightnessSleep,
                        SleepTimeout = pu.SleepTimeout,

                        Channels = pu.Channels?.ToList() ?? new(),
                        Groups = pu.Groups?.ToList() ?? new(),
                        Pictures = pu.Pictures?.ToList() ?? new(),
                        Buttons = pu.Buttons?.ToList() ?? new()
                    };

                    UpdateControlBlock();
                    break;
                }

            case NetGateConfigDto gate:
                {
                    _netGate = NormalizeNetGate(gate);
                    _importInfo = "Конфигурация NETGATE загружена. " + "Запись этой конфигурации на устройство пока не реализована.";
                    break;
                }

            default:
                throw new NotSupportedException(
                    $"Тип {config.GetType().Name} не поддерживается.");
        }

        var physicalSid = _deviceParameters.Sid;
        var physicalUuid = _deviceParameters.Uuid;

        _deviceParameters = new DeviceParameters
        {
            Sid = !string.IsNullOrWhiteSpace(physicalSid) ? physicalSid : Device.SystemId.ToString("X8"),

            Uuid = config.Uuid?.ToString("D") ?? physicalUuid ?? (Device.Uuid != Guid.Empty ? Device.Uuid.ToString("D") : string.Empty),

            Mac = config.Mac ?? string.Empty,
            Ip = config.Ip ?? string.Empty,
            Mask = config.Mask ?? string.Empty,
            Gateway = config.Gateway ?? string.Empty
        };

        SetImportedIdentityReferences(config.PkListSid, config.PkListUuid);
    }

    /// <summary>
    /// Нормализует вложенные коллекции NETGATE после десериализации.
    /// </summary>
    private static NetGateConfigDto NormalizeNetGate(
        NetGateConfigDto config)
    {
        config.Conveyors ??= new();
        config.Channels ??= new();
        config.Pictures ??= new();

        foreach(var conveyor in config.Conveyors)
        {
            conveyor.SourceA ??= new();
            conveyor.SourceB ??= new();
            conveyor.SourceC ??= new();
            conveyor.Destination ??= new();

            conveyor.SourceA.Protocol ??= string.Empty;
            conveyor.SourceB.Protocol ??= string.Empty;
            conveyor.SourceC.Protocol ??= string.Empty;
            conveyor.Destination.Protocol ??= string.Empty;
        }

        return config;
    }

    /// <summary>
    /// Записывает конфигурацию на устройство и сохраняет полный DTO в БД.
    /// Для NETGATE (сетевая запись пока не реализована) выполняет сохранение DTO только в БД.
    /// </summary>
    private async Task Save()
    {
        if(_saving)
            return;

        _saving = true;
        _error = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigEdit))
            {
                _error = "Недостаточно прав для изменения конфигурации.";
                return;
            }

            var dto = BuildCurrentDatabaseDto();

            await ValidateDatabaseIdentityAsync(dto);

            await PrepareExistingDatabaseRecordAsync(dto);

            if(_netGate is not null)
            {
                var netGateId = await ConfigRepository.SaveAsync(dto);
                _importInfo = $"Конфигурация NETGATE сохранена в БД. ID записи: {netGateId}.";
                MudDialog.Close(DialogResult.Ok(true));
                return;
            }

            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigWriteDevice))
            {
                _error = "Недостаточно прав для записи на устройство.";
                return;
            }

            if(_exec is null && _control is null)
            {
                _error = "Нет конфигурации для записи.";
                return;
            }

            var parameters = BuildDeviceParametersForWrite(dto);

            var parameterResult = Runtime.WriteDeviceParameters(
                Device.Address,
                Device.Port,
                parameters);

            if(!parameterResult.Success)
            {
                _error = "Не удалось отправить SID/UUID и сетевые параметры: " +
                         parameterResult.Error;
                return;
            }

            _deviceParameters = parameters;

            (bool Success, string? Error) writeResult;

            if(_exec is not null)
            {
                writeResult = await Runtime.WriteExecConfigAsync(
                    Device.Address,
                    Device.Port,
                    _exec);
            }
            else
            {
                writeResult = await Runtime.WriteControlConfigAsync(
                    Device.Address,
                    Device.Port,
                    _control!);
            }

            if(!writeResult.Success)
            {
                _error = "Параметры SID/UUID отправлены, но устройство не подтвердило " +
                         "запись основной конфигурации: " + writeResult.Error;
                return;
            }

            try
            {
                await ConfigRepository.SaveAsync(dto);
            }
            catch(Exception dbException)
            {
                _error = "Устройство подтвердило запись конфигурации, но сохранить " +
                         "её в БД не удалось: " + dbException.GetBaseException().Message;
                return;
            }

            MudDialog.Close(DialogResult.Ok(true));
        }
        catch(Exception ex)
        {
            _error = ex.GetBaseException().Message;
        }
        finally
        {
            _saving = false;
        }
    }


    /// <summary>
    /// Отправляет отдельный флаг запроса прошивки DIM220.
    /// Он не используется при обычном сохранении конфигурации.
    /// </summary>
    private async Task RequestDim220FirmwareAsync()
    {
        if(_firmwareRequesting || !_canWriteConfig ||
           !LiveDeviceTypes.IsDim220(Device.Type))
            return;

        _firmwareRequesting = true;
        _dimmerActionInfo = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigWriteDevice))
            {
                _dimmerActionInfo = "Недостаточно прав для отправки команды устройству.";
                return;
            }

            var result = await Runtime.RequestDim220FirmwareAsync(
                Device.Address,
                Device.Port);

            _dimmerActionInfo = result.Success
                ? "Флаг DeviceFirmware=0 принят устройством."
                : result.Error ?? "Не удалось отправить запрос прошивки.";
        }
        catch(Exception ex)
        {
            _dimmerActionInfo = ex.GetBaseException().Message;
        }
        finally
        {
            _firmwareRequesting = false;
        }
    }

    /// <summary>
    /// Пересчёт глобальных каналов EXEC.
    /// </summary>
    private void UpdateExecBlock()
    {
        if(_exec == null)
            return;

        var baseChannel = _exec.GetBaseChannel();

        foreach(var channel in _exec.Channels)
        {
            channel.GlobalIndex =
                baseChannel + channel.Local - 1;
        }
    }

    /// <summary>
    /// Обновляет глобальные индексы каналов DIM220 после изменения DeviceStartChannel.
    /// </summary>
    private void UpdateExecStartChannel()
    {
        if(_exec is null)
            return;

        if(_exec.StartChannel < 1)
            _exec.StartChannel = 1;

        foreach(var channel in _exec.Channels)
            channel.GlobalIndex = _exec.StartChannel + channel.Local - 1;
    }

    /// <summary>
    /// Пересчёт индексов каналов ПУ.
    /// </summary>
    private void UpdateControlBlock()
    {
        if(_control == null)
            return;

        var baseChannel =
            1 + (_control.Block - 1) *
            LiveConfigDefaults.ChannelsPerBlock;

        foreach(var channel in _control.Channels)
        {
            channel.Index =
                baseChannel + channel.Local - 1;
        }
    }

    /// <summary>
    /// Закрытие диалога.
    /// </summary>
    private void Close()
    {
        MudDialog.Cancel();
    }
}
