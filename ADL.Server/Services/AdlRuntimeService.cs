using Adl.Server.Services.Network;
using AdlpLib.Backup;
using AdlpLib.Core;
using AdlpLib.Core.Packet.Config;
using AdlpLib.Devices;
using AdlpLib.LiveConfig;
using System.Globalization;
using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace ADL.Server.Services;

/// <summary>
/// Содержит настройки сетевого протокола ADL.
/// </summary>
public sealed class AdlNetworkOptions
{
    /// <summary>
    /// IPv4-адрес сетевого интерфейса.
    /// 0.0.0.0 означает автоматический режим.
    /// </summary>
    public string Ip { get; set; } = "0.0.0.0";

    /// <summary>
    /// Номер блока ADL.
    /// </summary>
    public int Block { get; set; } = 1;

    /// <summary>
    /// Определяет, должен ли запускаться сетевой протокол ADL.
    /// </summary>
    public bool Enabled { get; set; } = true;
}

public sealed class DeviceParameters
{
    public string Sid { get; set; } = "";
    public string Uuid { get; set; } = "";
    public string Mac { get; set; } = "";
    public string Ip { get; set; } = "";
    public string Mask { get; set; } = "";
    public string Gateway { get; set; } = "";
}

/// <summary>
/// Снимок состояния устройства для веб-интерфейса.
/// </summary>
public sealed class DeviceSnapshot
{
    /// <summary>IP-адрес устройства.</summary>
    public string Address { get; init; } = string.Empty;

    /// <summary>UDP-порт устройства.</summary>
    public int Port { get; init; }

    /// <summary>Тип устройства.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>UUID устройства.</summary>
    public Guid Uuid { get; init; }

    /// <summary>Системный идентификатор SID.</summary>
    public uint SystemId { get; init; }

    /// <summary>Номер блока.</summary>
    public int Block { get; init; }

    /// <summary>Возможности устройства из STATUS (для DIM220 ожидается 0x0007: EXEC|DC|DIM).</summary>
    public BlockCapability Capability { get; init; }

    /// <summary>Количество каналов.</summary>
    public int Channels { get; init; }

    /// <summary>Время последней активности в миллисекундах от запуска ядра.</summary>
    public long LastActivity { get; init; }

    /// <summary>Время с момента последней активности в миллисекундах.</summary>
    public long InactiveFor { get; init; }

    /// <summary>MAC-адрес, полученный из Ethernet-кадра.</summary>
    public string MacAddress { get; init; } = string.Empty;

    /// <summary>Устройство присутствует в реестре ядра.</summary>
    public bool Online { get; init; }
}

/// <summary>
/// Управляет сетевым ядром ADL в течение всего времени работы веб-сервера.
/// Создаёт единственный экземпляр Configurator для всего приложения.
/// </summary>
public sealed class AdlRuntimeService : IHostedService, IDisposable
{
    private readonly NetworkSettingsStore _settingsStore;
    private readonly ILogger<AdlRuntimeService> _logger;
    private readonly IConfiguration _configuration;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _networkSettingsLock = new(1, 1);
    private Configurator? _configurator;
    private Net? _net;
    private BackupCfgModule? _backup;
    private LiveConfigModule? _live;
    private bool _started;
    private bool _acceptUdpStatusPackets = true;
    private readonly ConcurrentDictionary<string, string> _deviceMacAddresses = new(StringComparer.OrdinalIgnoreCase);
    private string _activeIp = "0.0.0.0";

    public string ActiveIp
    {
        get
        {
            lock(_sync)
                return _activeIp;
        }
    }
    public string? LastError { get; private set; }

    public AdlRuntimeService(ILogger<AdlRuntimeService> logger, IConfiguration configuration, NetworkSettingsStore settingsStore)
    {
        _logger = logger;
        _configuration = configuration;
        _settingsStore = settingsStore;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Защита от повторного вызова StartAsync при ошибочной повторной регистрации службы.
        lock(_sync)
        {
            if(_started)
            {
                _logger.LogWarning(
                    "ADL protocol runtime is already running on {Address}; duplicate start was ignored.",
                    _activeIp);
                return;
            }
        }

        var enabled = _configuration.GetValue("AdlNetwork:Enabled", true);

        if(!enabled)
        {
            _logger.LogInformation(
                "ADL network runtime is disabled by configuration.");

            return;
        }

        var block = Math.Clamp(
            _configuration.GetValue("AdlNetwork:Block", 1),
            0,
            255);

        var savedSettings = await _settingsStore.LoadAsync(cancellationToken);

        string ipText;

        if(savedSettings.DiscoveryMode == DeviceDiscoveryMode.L2)
        {
            // В чистом L2-режиме UDP-сокет привязывается ко всем адресам:
            // выбор конкретного IPv4 не требуется.
            ipText = IPAddress.Any.ToString();
            _logger.LogInformation(
                "L2-only discovery is enabled; ADL UDP transport is bound to all interfaces.");
        }
        else if(!string.IsNullOrWhiteSpace(savedSettings.IPv4Address))
        {
            ipText = savedSettings.IPv4Address;
            _logger.LogInformation(
                "Using saved ADL network address: {Address}",
                ipText);
        }
        else
        {
            ipText = _configuration["AdlNetwork:Ip"] ?? "0.0.0.0";
        }

        if(!IPAddress.TryParse(ipText, out var ip) ||
           ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            LastError = $"Некорректный IPv4-адрес: {ipText}";
            _logger.LogError("{Error}", LastError);
            return;
        }

        StartRuntime(
            ip,
            block,
            savedSettings.DiscoveryMode != DeviceDiscoveryMode.L2);
    }

    private bool StartRuntime(
        IPAddress ip,
        int block,
        bool acceptUdpStatusPackets = true)
    {
        Configurator? configurator = null;

        try
        {
            var network = new Network.NetworkInterface(
                ip,
                IPAddress.Any,
                ip.Equals(IPAddress.Any) ? "Automatic" : ip.ToString());

            var net = new Net(network)
            {
                AcceptUdpStatusPackets = acceptUdpStatusPackets
            };

            var rawGuid = new byte[16];
            var nameBytes = Encoding.UTF8.GetBytes("ADLWEB");
            Array.Copy(nameBytes, rawGuid, nameBytes.Length);
            rawGuid[15] = 1;

            configurator = new Configurator(net, new Guid(rawGuid));

            var backup = new BackupCfgModule();
            var live = new LiveConfigModule();

            configurator.AddModule(backup);
            configurator.AddModule(live);
            configurator.SetBlock(block);

            if(!configurator.Init())
            {
                configurator.Uninit();

                LastError =
                    $"Не удалось запустить протокол ADL на интерфейсе {ip}: UDP-порты заняты или недоступны.";

                return false;
            }

            lock(_sync)
            {
                _configurator = configurator;
                _net = net;
                _backup = backup;
                _live = live;
                _activeIp = ip.ToString();
                _started = true;
                _acceptUdpStatusPackets = acceptUdpStatusPackets;
                LastError = null;
            }

            _logger.LogInformation(
                "ADL protocol runtime started on interface {Address}, block {Block}. UDP STATUS discovery: {UdpStatusDiscovery}.",
                ip,
                block,
                acceptUdpStatusPackets ? "enabled" : "disabled (L2-only mode)");

            return true;
        }
        catch(Exception ex)
        {
            configurator?.Uninit();

            LastError = ex.GetBaseException().Message;
            _logger.LogError(ex, "ADL protocol runtime could not be started.");

            return false;
        }
    }

    private void StopRuntime()
    {
        lock(_sync)
        {
            if(_configurator != null)
            {
                _configurator.Uninit();
                _configurator = null;
            }

            _net = null;
            _backup = null;
            _live = null;
            _started = false;
        }
    }

    public async Task<bool> ApplyNetworkSettingsAsync(
        NetworkSettings settings,
        CancellationToken cancellationToken = default)
    {
        await _networkSettingsLock.WaitAsync(cancellationToken);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if(settings == null || string.IsNullOrWhiteSpace(settings.IPv4Address))
            {
                LastError = "Не указан IPv4-адрес сетевого интерфейса.";
                return false;
            }

            if(!IPAddress.TryParse(settings.IPv4Address, out var ip) ||
               ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                LastError = "Некорректный IPv4-адрес.";
                return false;
            }

            bool wasRunning;
            string previousIp;
            bool previousAcceptUdpStatusPackets;

            lock(_sync)
            {
                wasRunning = _started;
                previousIp = _activeIp;
                previousAcceptUdpStatusPackets = _acceptUdpStatusPackets;
            }

            var block = Math.Clamp(
                _configuration.GetValue("AdlNetwork:Block", 1),
                0,
                255);

            // Сначала освобождаем старые UDP-сокеты, затем запускаем выбранный интерфейс.
            StopRuntime();

            var acceptUdpStatusPackets = settings.DiscoveryMode != DeviceDiscoveryMode.L2;

            if(!StartRuntime(ip, block, acceptUdpStatusPackets))
            {
                var requestedError = LastError ??
                    $"Не удалось запустить протокол ADL на интерфейсе {ip}.";

                // При неудачном переключении возвращаем прежний рабочий интерфейс.
                if(wasRunning && IPAddress.TryParse(previousIp, out var previousAddress))
                {
                    if(StartRuntime(previousAddress, block, previousAcceptUdpStatusPackets))
                    {
                        LastError = $"{requestedError} Предыдущий интерфейс {previousIp} восстановлен.";
                        _logger.LogWarning(
                            "Could not switch ADL runtime to {RequestedAddress}; restored {PreviousAddress}.",
                            ip,
                            previousIp);
                    }
                    else
                    {
                        var restoreError = LastError ?? "Неизвестная ошибка восстановления.";
                        LastError = $"{requestedError} Не удалось восстановить предыдущий интерфейс {previousIp}: {restoreError}";
                    }
                }
                else
                {
                    LastError = requestedError;
                }

                return false;
            }

            await _settingsStore.SaveAsync(settings, cancellationToken);
            return true;
        }
        finally
        {
            _networkSettingsLock.Release();
        }
    }

    /// <summary>
    /// Передаёт пакет, полученный L2-приёмником, в штатный обработчик ADLPDS.
    /// </summary>
    public void ReceiveDiscoveredPacket(IPEndPoint endpoint, byte[] packet)
    {
        lock(_sync)
        {
            if(_started && _configurator is not null)
                _configurator.ReceiveUDP(endpoint, packet);
        }
    }

    /// <summary>
    /// Сохраняет MAC-адрес, связанный с UUID и номером блока устройства.
    /// </summary>
    public void RegisterDeviceMac(Guid uuid, int block, string macAddress)
    {
        if(uuid == Guid.Empty || string.IsNullOrWhiteSpace(macAddress))
            return;

        _deviceMacAddresses[$"{uuid:N}:{block}"] = macAddress;
    }

    /// <summary>
    /// Читает MAC-адрес устройства через ADLPDS GET_PARAM.
    /// Используется веб-реестром, когда адрес не был получен из Ethernet-кадра.
    /// </summary>
    public async Task<(string? Mac, string? Error)> ReadDeviceMacAddressAsync(
        string address,
        int port,
        CancellationToken cancellationToken = default)
    {
        var device = FindDevice(address, port);

        LiveConfigModule? live;
        lock(_sync)
            live = _started ? _live : null;

        if(device?.Endpoint is null || live is null)
            return (null, "Устройство или сетевое ядро больше недоступно.");

        var item = new GetParamItem(
            new ParamDataId(
                ObjectCode.PARAM_OBJECT_DEVICE,
                0,
                0,
                ParamCode.DeviceNetMAC),
            ParamDataType.PARAM_DATA_TYPE_RAW);

        var completion = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        bool sent;

        try
        {
            sent = live.ReadParameters(
                device.Endpoint,
                new[] { item },
                (fields, ok) =>
                {
                    if(!ok || fields is null)
                    {
                        completion.TrySetResult(null);
                        return;
                    }

                    var field = fields.FirstOrDefault(
                        value => value.Id.Param == ParamCode.DeviceNetMAC);
                    var macBytes = field?.Value?.Value;

                    completion.TrySetResult(
                        macBytes is { Length: >= 6 }
                            ? string.Join(":", macBytes.Take(6).Select(value => value.ToString("X2")))
                            : null);
                },
                5000);
        }
        catch(Exception ex)
        {
            return (null, ex.GetBaseException().Message);
        }

        if(!sent)
            return (null, "Не удалось отправить запрос MAC-адреса.");

        try
        {
            var mac = await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(8),
                cancellationToken);

            return string.IsNullOrWhiteSpace(mac)
                ? (null, "Устройство не вернуло MAC-адрес.")
                : (mac, null);
        }
        catch(TimeoutException)
        {
            return (null, "Истекло время ожидания MAC-адреса устройства.");
        }
    }

    /// <summary>
    /// Сохраняет прямой Ethernet-маршрут к устройству по его MAC-адресу.
    /// Дополнительный IPv4-адрес сервера в подсети устройства не требуется.
    /// </summary>
    public void RegisterDeviceRoute(
        IPAddress deviceAddress,
        Func<IPEndPoint, byte[], bool> send)
    {
        lock(_sync)
        {
            if(_started)
                _net?.RegisterDeviceRoute(deviceAddress, send);
        }
    }

    /// <summary>
    /// Удаляет сохранённые L2-маршруты при остановке или перезапуске захвата.
    /// </summary>
    public void ClearDeviceRoutes()
    {
        lock(_sync)
        {
            if(_started)
                _net?.ClearDeviceRoutes();
        }
    }

    /// <summary>
    /// Возвращает список обнаруженных устройств ADL.
    /// </summary>
    public IReadOnlyList<DeviceSnapshot> GetDevices()
    {
        lock(_sync)
        {
            if(_configurator == null)
                return Array.Empty<DeviceSnapshot>();

            var now = _configurator.Milliseconds;

            return _configurator.GetDevices()
                .Select(d => new DeviceSnapshot
                {
                    Address = d.Endpoint.Address.ToString(),
                    Port = d.Endpoint.Port,
                    Type = d.Name,
                    Uuid = d.Uuid,
                    SystemId = d.SystemId,
                    Block = d.Block,
                    Capability = d.Capability,
                    Channels = d.Channels,
                    LastActivity = d.LastActivity,
                    InactiveFor = Math.Max(0, now - d.LastActivity),
                    MacAddress = _deviceMacAddresses.TryGetValue($"{d.Uuid:N}:{d.Block}", out var mac) ? mac : string.Empty,
                    Online = true
                })
                .OrderBy(d => d.Address)
                .ThenBy(d => d.Block)
                .ToList();
        }
    }

    /// <summary>Finds the live protocol device represented by the web UI snapshot.</summary>
    private Device? FindDevice(string address, int port)
    {
        lock(_sync)
        {
            if(!_started || _configurator is null)
                return null;

            return _configurator.GetDevices().FirstOrDefault(d =>
                d.Endpoint is not null &&
                string.Equals(d.Endpoint.Address.ToString(), address, StringComparison.OrdinalIgnoreCase) &&
                d.Endpoint.Port == port);
        }
    }

    public async Task<(LiveExecConfig? Config, string? Error)> ReadExecConfigAsync(
        string address,
        int port,
        int channelCount,
        int streamCount = 2,
        CancellationToken cancellationToken = default,
        bool useDim220Profile = false)
    {
        var device = FindDevice(address, port);
        LiveConfigModule? live;
        lock(_sync) live = _started ? _live : null;

        if(device is null || live is null)
            return (null, "Устройство или сетевое ядро больше недоступно.");

        // The caller may know the normalized device type more reliably than STATUS.Name.
        // Keep the runtime-side check as a fallback for calls without an explicit type.
        bool isDim220 = useDim220Profile ||
            LiveDeviceTypes.IsDim220(device.Name ?? string.Empty);
        var config = new LiveExecConfig
        {
            Block = device.Block,
            DeviceBlock = device.Block
        };

        var completion = new TaskCompletionSource<(LiveExecConfig?, string?)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Action<ParamDataField[], bool> onRead = (fields, ok) =>
        {
            if(!ok)
            {
                completion.TrySetResult((null, "Устройство не ответило на запрос конфигурации."));
                return;
            }

            try
            {
                if(isDim220)
                    LiveConfigCodec.ApplyDim220Response(config, fields);
                else
                    LiveConfigCodec.ApplyExecResponse(config, fields);

                completion.TrySetResult((config, null));
            }
            catch(Exception ex)
            {
                completion.TrySetResult((null, ex.GetBaseException().Message));
            }
        };

        bool sent = isDim220
            ? live.ReadParametersWindowed(
                device.Endpoint!,
                LiveConfigCodec.BuildDim220ReadItems(24),
                onRead,
                MaxInFlight: 4,
                Timeout: 5000)
            : live.ReadParameters(
                device.Endpoint!,
                LiveConfigCodec.BuildExecReadItems(channelCount, streamCount),
                onRead);

        if(!sent)
            return (null, "Не удалось отправить запрос конфигурации.");

        try
        {
            return await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(isDim220 ? 35 : 20),
                cancellationToken);
        }
        catch(TimeoutException)
        {
            return (null, "Истекло время ожидания ответа устройства.");
        }
    }

    public async Task<(LiveControlConfig? Config, string? Error)> ReadControlConfigAsync(
        string address, int port, CancellationToken cancellationToken = default)
    {
        var device = FindDevice(address, port);
        LiveConfigModule? live;
        lock(_sync) live = _started ? _live : null;

        if(device is null || live is null)
            return (null, "Устройство или сетевое ядро больше недоступно.");


        var config = new LiveControlConfig { Block = device.Block > 0 ? device.Block : 1 };
        bool color = LiveDeviceTypes.IsColorPanel(device.Name ?? "");
        var completion = new TaskCompletionSource<(LiveControlConfig?, string?)>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool sent = live.ReadParametersWindowed(device.Endpoint!,
            LiveConfigCodec.BuildControlReadItems(
                LiveConfigDefaults.ControlChannels,
                LiveConfigDefaults.ControlGroups,
                LiveConfigDefaults.ControlPictures,
                color),
            MaxInFlight: 4,
            Callback: (fields, ok) =>
            {
                if(!ok)
                {
                    completion.TrySetResult((null, "Устройство не ответило на запрос конфигурации."));
                    return;
                }

                try
                {
                    LiveConfigCodec.ApplyControlResponse(config, fields);
                    completion.TrySetResult((config, null));
                }
                catch(Exception ex)
                {
                    completion.TrySetResult((null, ex.GetBaseException().Message));
                }
            });

        if(!sent)
            return (null, "Не удалось отправить запрос конфигурации.");

        try { return await completion.Task.WaitAsync(TimeSpan.FromSeconds(45), cancellationToken); }
        catch(TimeoutException) { return (null, "Истекло время ожидания ответа устройства."); }
    }

    public async Task<(bool Success, string? Error)> WriteExecConfigAsync(
        string address, int port, LiveExecConfig config, CancellationToken cancellationToken = default)
    {
        var device = FindDevice(address, port);
        LiveConfigModule? live;
        lock(_sync) live = _started ? _live : null;
        if(device is null || live is null)
            return (false, "Устройство или сетевое ядро больше недоступно.");

        bool isDim220 = LiveDeviceTypes.IsDim220(device.Name ?? string.Empty);
        var fields = isDim220
            ? LiveConfigCodec.BuildDim220WriteFields(config)
            : LiveConfigCodec.BuildExecWriteFields(config);

        var completion = new TaskCompletionSource<(bool Success, string? Error)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        bool sent = live.WriteParameters(
            device.Endpoint!,
            fields,
            (_, ok) => completion.TrySetResult(ok
                ? (true, null)
                : (false, "Устройство отклонило запись конфигурации.")));

        if(!sent)
            return (false, "Не удалось отправить конфигурацию.");

        try
        {
            var result = await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(isDim220 ? 75 : 45),
                cancellationToken);

            if(result.Item1 && isDim220)
            {
                // DIM220 сохраняет каналы/поток через saveConfigs примерно через 1 секунду.
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }

            return result;
        }
        catch(TimeoutException)
        {
            return (false, "Истекло время ожидания подтверждения записи.");
        }
    }

    /// <summary>
    /// Отдельно выставляет DIM220 DeviceFirmware=0 — флаг запроса прошивки.
    /// Это не команда сохранения конфигурации.
    /// </summary>
    public async Task<(bool Success, string? Error)> RequestDim220FirmwareAsync(
        string address,
        int port,
        CancellationToken cancellationToken = default)
    {
        var device = FindDevice(address, port);
        if(device is null || !LiveDeviceTypes.IsDim220(device.Name ?? string.Empty))
            return (false, "Устройство DIM220 недоступно.");

        LiveConfigModule? live;
        lock(_sync)
            live = _started ? _live : null;

        if(live is null)
            return (false, "Сетевое ядро ADL недоступно.");

        var firmwareRequest = new ParamDataField(
            new ParamDataId(
                ObjectCode.PARAM_OBJECT_DEVICE,
                0,
                0,
                ParamCode.DeviceFirmware),
            new ParamDataValue((byte)0));

        var completion = new TaskCompletionSource<(bool, string?)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        bool sent = live.WriteParameters(
            device.Endpoint!,
            new[] { firmwareRequest },
            (_, ok) => completion.TrySetResult(ok
                ? (true, null)
                : (false, "DIM220 отклонил флаг запроса прошивки.")),
            5000);

        if(!sent)
            return (false, "Не удалось отправить DeviceFirmware=0.");

        try
        {
            return await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(10),
                cancellationToken);
        }
        catch(TimeoutException)
        {
            return (false, "DIM220 не подтвердил DeviceFirmware=0.");
        }
    }

    public async Task<(bool Success, string? Error)> WriteControlConfigAsync(
        string address, int port, LiveControlConfig config, CancellationToken cancellationToken = default)
    {
        var device = FindDevice(address, port);
        LiveConfigModule? live;
        lock(_sync) live = _started ? _live : null;
        if(device is null || live is null)
            return (false, "Устройство или сетевое ядро больше недоступно.");

        bool color = LiveDeviceTypes.IsColorPanel(device.Name ?? "");
        var completion = new TaskCompletionSource<(bool, string?)>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool sent = live.WriteParameters(device.Endpoint!, LiveConfigCodec.BuildControlWriteFields(config, color),
            (_, ok) => completion.TrySetResult(ok
                ? (true, null)
                : (false, "Устройство отклонило запись конфигурации.")));
        if(!sent) return (false, "Не удалось отправить конфигурацию.");
        try { return await completion.Task.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken); }
        catch(TimeoutException) { return (false, "Истекло время ожидания подтверждения записи."); }
    }

    public int OnlineDevices
    {
        get { lock(_sync) return _started && _configurator is not null ? _configurator.OnlineDevices : 0; }
    }

    public bool IsRunning { get { lock(_sync) return _started; } }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        StopRuntime();

        _logger.LogInformation("ADL protocol runtime stopped.");

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        StopAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public async Task<(DeviceParameters? Parameters, string? Error)> ReadDeviceParametersAsync(
        string address,
        int port,
        CancellationToken cancellationToken = default)
    {
        var device = FindDevice(address, port);

        LiveConfigModule? live;
        lock(_sync)
            live = _started ? _live : null;

        if(device?.Endpoint is null || live is null)
            return (null, "Устройство или сетевое ядро больше недоступно.");

        // UUID читается отдельным GET_PARAM — некоторые прошивки не возвращают
        // его корректно в общей выборке вместе с остальными параметрами.
        var items = new[]
        {
            new GetParamItem(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0, ParamCode.DeviceNetMAC),
                ParamDataType.PARAM_DATA_TYPE_RAW),

            new GetParamItem(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0, ParamCode.DeviceNetIP),
                ParamDataType.PARAM_DATA_TYPE_U32),

            new GetParamItem(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0, ParamCode.DeviceNetMask),
                ParamDataType.PARAM_DATA_TYPE_U32),

            new GetParamItem(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0, ParamCode.DeviceNetGateway),
                ParamDataType.PARAM_DATA_TYPE_U32)
        };

        var completion = new TaskCompletionSource<(DeviceParameters? Parameters, string? Error)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        bool sent;

        try
        {
            sent = live.ReadParameters(
                device.Endpoint,
                items,
                (fields, ok) =>
                {
                    if(!ok || fields == null)
                    {
                        completion.TrySetResult((null,
                            "ПУ не ответило на запрос сетевых параметров."));
                        return;
                    }

                    try
                    {
                        var result = new DeviceParameters();

                        foreach(var field in fields)
                        {
                            var value = field.Value;
                            if(value == null)
                                continue;

                            switch(field.Id.Param)
                            {
                                case ParamCode.DeviceNetMAC:
                                    if(value.DataType == ParamDataType.PARAM_DATA_TYPE_RAW)
                                    {
                                        var macBytes = value.Value;
                                        if(macBytes is { Length: >= 6 })
                                            result.Mac = string.Join(":",
                                                macBytes.Take(6).Select(b => b.ToString("X2")));
                                    }
                                    break;

                                case ParamCode.DeviceNetIP:
                                    if(value.DataType == ParamDataType.PARAM_DATA_TYPE_U32)
                                        result.Ip = U32ToIp(value.GetU32Value());
                                    break;

                                case ParamCode.DeviceNetMask:
                                    if(value.DataType == ParamDataType.PARAM_DATA_TYPE_U32)
                                        result.Mask = U32ToIp(value.GetU32Value());
                                    break;

                                case ParamCode.DeviceNetGateway:
                                    if(value.DataType == ParamDataType.PARAM_DATA_TYPE_U32)
                                        result.Gateway = U32ToIp(value.GetU32Value());
                                    break;
                            }
                        }

                        completion.TrySetResult((result, null));
                    }
                    catch(Exception ex)
                    {
                        completion.TrySetResult((null, ex.GetBaseException().Message));
                    }
                },
                5000);
        }
        catch(Exception ex)
        {
            return (null, ex.GetBaseException().Message);
        }

        if(!sent)
            return (null, "Не удалось отправить запрос сетевых параметров.");

        (DeviceParameters? Parameters, string? Error) readResult;

        try
        {
            readResult = await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(12),
                cancellationToken);
        }
        catch(TimeoutException)
        {
            return (null, "Истекло время ожидания сетевых параметров ПУ.");
        }

        if(readResult.Parameters is null)
            return readResult;

        // SID и UUID читаются отдельными GET_PARAM, как в старом WinForms-клиенте.
        var sid = await ReadDeviceSidAsync(
            live,
            device.Endpoint,
            cancellationToken);

        readResult.Parameters.Sid = !string.IsNullOrWhiteSpace(sid)
            ? sid
            : device.SystemId.ToString("X8");

        var uuid = await ReadDeviceUuidAsync(
            live,
            device.Endpoint,
            cancellationToken);

        readResult.Parameters.Uuid = !string.IsNullOrWhiteSpace(uuid)
            ? uuid
            : device.Uuid != Guid.Empty
                ? device.Uuid.ToString("D")
                : string.Empty;

        return (readResult.Parameters, null);
    }

    /// <summary>
    /// Читает DeviceSystemId отдельным GET_PARAM. При отсутствии ответа возвращает null:
    /// вызывающий код использует SID из STATUS, если он доступен.
    /// </summary>
    private async Task<string?> ReadDeviceSidAsync(
        LiveConfigModule live,
        IPEndPoint endpoint,
        CancellationToken cancellationToken)
    {
        var item = new GetParamItem(
            new ParamDataId(
                ObjectCode.PARAM_OBJECT_DEVICE,
                0,
                0,
                ParamCode.DeviceSystemId),
            ParamDataType.PARAM_DATA_TYPE_U32);

        var completion = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        bool sent;

        try
        {
            sent = live.ReadParameters(
                endpoint,
                new[] { item },
                (fields, ok) =>
                {
                    if(!ok || fields == null)
                    {
                        completion.TrySetResult(null);
                        return;
                    }

                    try
                    {
                        var field = fields.FirstOrDefault(
                            f => f.Id.Param == ParamCode.DeviceSystemId);
                        var value = field?.Value;

                        completion.TrySetResult(
                            value?.DataType == ParamDataType.PARAM_DATA_TYPE_U32
                                ? value.GetU32Value().ToString("X8")
                                : null);
                    }
                    catch(Exception ex)
                    {
                        _logger.LogDebug(
                            ex,
                            "Could not parse DeviceSystemId returned by {Address}:{Port}.",
                            endpoint.Address,
                            endpoint.Port);
                        completion.TrySetResult(null);
                    }
                },
                5000);
        }
        catch(Exception ex)
        {
            _logger.LogDebug(
                ex,
                "Could not send the separate DeviceSystemId request to {Address}:{Port}.",
                endpoint.Address,
                endpoint.Port);
            return null;
        }

        if(!sent)
        {
            _logger.LogDebug(
                "Could not send the separate DeviceSystemId request to {Address}:{Port}.",
                endpoint.Address,
                endpoint.Port);
            return null;
        }

        try
        {
            return await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(8),
                cancellationToken);
        }
        catch(TimeoutException)
        {
            _logger.LogDebug(
                "Timed out while reading DeviceSystemId from {Address}:{Port}.",
                endpoint.Address,
                endpoint.Port);
            return null;
        }
    }

    /// <summary>
    /// Читает DeviceUUID отдельным GET_PARAM. При отсутствии ответа возвращает null:
    /// вызывающий код использует UUID из STATUS, если он доступен.
    /// </summary>
    private async Task<string?> ReadDeviceUuidAsync(
        LiveConfigModule live,
        IPEndPoint endpoint,
        CancellationToken cancellationToken)
    {
        var item = new GetParamItem(
            new ParamDataId(
                ObjectCode.PARAM_OBJECT_DEVICE,
                0,
                0,
                ParamCode.DeviceUUID),
            ParamDataType.PARAM_DATA_TYPE_RAW);

        var completion = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        bool sent;

        try
        {
            sent = live.ReadParameters(
                endpoint,
                new[] { item },
                (fields, ok) =>
                {
                    if(!ok || fields == null)
                    {
                        completion.TrySetResult(null);
                        return;
                    }

                    try
                    {
                        var field = fields.FirstOrDefault(
                            f => f.Id.Param == ParamCode.DeviceUUID);
                        var uuidBytes = field?.Value?.Value;

                        completion.TrySetResult(
                            uuidBytes is { Length: >= 16 }
                                ? new Guid(uuidBytes.AsSpan(0, 16)).ToString("D")
                                : null);
                    }
                    catch(Exception ex)
                    {
                        _logger.LogDebug(
                            ex,
                            "Could not parse DeviceUUID returned by {Address}:{Port}.",
                            endpoint.Address,
                            endpoint.Port);
                        completion.TrySetResult(null);
                    }
                },
                5000);
        }
        catch(Exception ex)
        {
            _logger.LogDebug(
                ex,
                "Could not send the separate DeviceUUID request to {Address}:{Port}.",
                endpoint.Address,
                endpoint.Port);
            return null;
        }

        if(!sent)
        {
            _logger.LogDebug(
                "Could not send the separate DeviceUUID request to {Address}:{Port}.",
                endpoint.Address,
                endpoint.Port);
            return null;
        }

        try
        {
            return await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(8),
                cancellationToken);
        }
        catch(TimeoutException)
        {
            _logger.LogDebug(
                "Timed out while reading DeviceUUID from {Address}:{Port}.",
                endpoint.Address,
                endpoint.Port);
            return null;
        }
    }

    public (bool Success, string? Error) WriteDeviceParameters(
    string address,
    int port,
    DeviceParameters parameters)
    {
        var device = FindDevice(address, port);

        Configurator? configurator;
        lock(_sync)
            configurator = _started ? _configurator : null;

        if(device?.Endpoint is null || configurator is null)
            return (false, "Устройство или сетевое ядро больше недоступно.");

        try
        {
            if(!uint.TryParse(parameters.Sid, NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out uint sid))
                throw new ArgumentException($"Некорректный SID: {parameters.Sid}");

            if(!Guid.TryParse(parameters.Uuid, out var uuid))
                throw new ArgumentException($"Некорректный UUID: {parameters.Uuid}");

            var fields = new List<ParamDataField>
        {
            new(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0,
                    ParamCode.DeviceSystemId),
                new ParamDataValue(sid)),

            new(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0,
                    ParamCode.DeviceUUID),
                new ParamDataValue(
                    ParamDataType.PARAM_DATA_TYPE_RAW,
                    uuid.ToByteArray())),

            new(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0,
                    ParamCode.DeviceNetMAC),
                new ParamDataValue(
                    ParamDataType.PARAM_DATA_TYPE_RAW,
                    ParseMac(parameters.Mac))),

            new(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0,
                    ParamCode.DeviceNetIP),
                new ParamDataValue(IpToU32(parameters.Ip))),

            new(
                new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0,
                    ParamCode.DeviceNetMask),
                new ParamDataValue(IpToU32(parameters.Mask)))
        };

            if(!string.IsNullOrWhiteSpace(parameters.Gateway))
            {
                fields.Add(new ParamDataField(
                    new ParamDataId(ObjectCode.PARAM_OBJECT_DEVICE, 0, 0,
                        ParamCode.DeviceNetGateway),
                    new ParamDataValue(IpToU32(parameters.Gateway))));
            }

            int transaction = configurator.Config.SetParameters(device.Endpoint, fields.ToArray());

            if(transaction < 0)
            {
                return (
                    false,
                    "Не удалось отправить параметры устройства."
                );
            }

            return (true, null);
        }
        catch(Exception ex)
        {
            return (false, ex.GetBaseException().Message);
        }
    }

    private static string U32ToIp(uint value)
    {
        return $"{(value >> 24) & 0xFF}.{(value >> 16) & 0xFF}.{(value >> 8) & 0xFF}.{value & 0xFF}";
    }

    private static uint IpToU32(string value)
    {
        if(!IPAddress.TryParse(value, out var ip) ||
           ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            throw new ArgumentException($"Некорректный IPv4-адрес: {value}");

        var bytes = ip.GetAddressBytes();

        return (uint)bytes[0] << 24 |
               (uint)bytes[1] << 16 |
               (uint)bytes[2] << 8 |
               bytes[3];
    }

    private static byte[] ParseMac(string value)
    {
        var parts = value.Split(':', '-', '.');

        if(parts.Length != 6 ||
           parts.Any(p => p.Length != 2 ||
                          !byte.TryParse(p, NumberStyles.HexNumber, null, out _)))
            throw new ArgumentException($"Некорректный MAC-адрес: {value}");

        return parts.Select(p => byte.Parse(p, NumberStyles.HexNumber)).ToArray();
    }
}

