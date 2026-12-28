using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ADL.Server.Services;
using AdlpLib.Core;
using AdlpLib.Core.Packet;
using AdlpLib.Core.Packet.Status;
using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore;
using SharpPcap;

namespace Adl.Server.Services.Network;

/// <summary>
/// Пассивно обнаруживает ADL-устройства по Ethernet-кадрам.
/// Полученный UDP payload передаётся в штатное ядро ADLPDS.
/// В реестр допускаются только устройства с MAC из включённых диапазонов БД.
/// </summary>
public sealed class L2DeviceDiscoveryService : IHostedService, IDisposable
{
    private const int AdlpdsPort = 20000;
    private const long MaxMacAddress = 0xFFFFFFFFFFFFL;
    private static int _ipIdentification;

    private readonly record struct DeviceKey(Guid Uuid, int Block);

    private sealed record CaptureAdapter(
        NetworkInterfaceInfo Primary,
        IPAddress[] Addresses);

    private sealed record CaptureInterfaceContext(
        string Name,
        string MacAddress,
        byte[] MacBytes,
        IPAddress[] Addresses);

    private sealed class DeviceRouteState
    {
        private readonly object _sync = new();
        private bool _probing;
        private IPAddress? _selectedLocalAddress;

        public IPAddress[] CandidateAddresses { get; }

        public DeviceRouteState(IPAddress[] candidateAddresses)
        {
            CandidateAddresses = candidateAddresses;
        }

        public IPAddress? SelectedLocalAddress
        {
            get
            {
                lock(_sync)
                    return _selectedLocalAddress;
            }
        }

        public bool TryBeginProbe()
        {
            lock(_sync)
            {
                if(_selectedLocalAddress is not null || _probing)
                    return false;

                _probing = true;
                return true;
            }
        }

        public void EndProbe()
        {
            lock(_sync)
                _probing = false;
        }

        public bool TrySelect(IPAddress address)
        {
            if(!CandidateAddresses.Any(candidate => candidate.Equals(address)))
                return false;

            lock(_sync)
            {
                _selectedLocalAddress ??= address;
                return _selectedLocalAddress.Equals(address);
            }
        }

        public IPAddress[] GetCandidateAddresses()
        {
            lock(_sync)
            {
                if(_selectedLocalAddress is not null)
                    return new[] { _selectedLocalAddress };

                return CandidateAddresses;
            }
        }
    }

    private sealed record DeviceRouteRegistration(
        IPAddress DeviceAddress,
        DeviceRouteState State,
        ICaptureDevice CaptureDevice);

    private sealed class AddressProbe
    {
        public TaskCompletionSource<bool> Conflict { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed record ArpFrame(
        ushort Operation,
        byte[] SenderMac,
        IPAddress SenderAddress,
        IPAddress TargetAddress);

    private readonly NetworkSettingsStore _settingsStore;
    private readonly NetworkInterfaceService _networkInterfaceService;
    private readonly AdlRuntimeService _runtime;
    private readonly IDbContextFactory<AdlpDbContext> _dbContextFactory;
    private readonly ILogger<L2DeviceDiscoveryService> _logger;
    private readonly SemaphoreSlim _sync = new(1, 1);

    private readonly List<ICaptureDevice> _captureDevices = new();
    private readonly ConcurrentDictionary<ICaptureDevice, CaptureInterfaceContext> _captureLocalAddresses = new();
    private readonly ConcurrentDictionary<(ICaptureDevice Device, IPAddress Address), CaptureInterfaceContext> _localArpAddresses = new();
    private readonly ConcurrentDictionary<(ICaptureDevice Device, IPAddress Address), AddressProbe> _addressProbes = new();
    private readonly ConcurrentDictionary<(ICaptureDevice Device, IPAddress Address), byte> _reservedLocalAddresses = new();
    private readonly ConcurrentDictionary<DeviceKey, byte> _pendingDevices = new();
    private readonly ConcurrentDictionary<DeviceKey, DeviceRouteRegistration> _deviceRoutes = new();
    private (long Start, long End)[] _enabledMacRanges = Array.Empty<(long Start, long End)>();

    /// <summary>Последняя ошибка запуска L2-захвата.</summary>
    public string? LastError { get; private set; }

    public L2DeviceDiscoveryService(
        NetworkSettingsStore settingsStore,
        NetworkInterfaceService networkInterfaceService,
        AdlRuntimeService runtime,
        IDbContextFactory<AdlpDbContext> dbContextFactory,
        ILogger<L2DeviceDiscoveryService> logger)
    {
        _settingsStore = settingsStore;
        _networkInterfaceService = networkInterfaceService;
        _runtime = runtime;
        _dbContextFactory = dbContextFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = await _settingsStore.LoadAsync(cancellationToken);
        await ApplySettingsAsync(settings, cancellationToken);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        StopCapture();
        _runtime.ClearDeviceRoutes();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Применяет настройки режима обнаружения без перезапуска всего сервера.
    /// </summary>
    public async Task ApplySettingsAsync(
        NetworkSettings settings,
        CancellationToken cancellationToken = default)
    {
        await _sync.WaitAsync(cancellationToken);
        try
        {
            StopCapture();
            _runtime.ClearDeviceRoutes();
            _enabledMacRanges = Array.Empty<(long Start, long End)>();
            LastError = null;

            if(settings.DiscoveryMode == DeviceDiscoveryMode.Udp)
            {
                _logger.LogInformation("Device discovery mode: UDP.");
                return;
            }

            // Фильтр загружается из общей БД перед запуском захвата.
            // При ошибке БД или пустом списке работаем по принципу запрета по умолчанию.
            try
            {
                await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
                var ranges = await db.MacAddressRanges
                    .AsNoTracking()
                    .Where(x => x.IsEnabled &&
                                x.StartAddress >= 0 &&
                                x.EndAddress >= x.StartAddress &&
                                x.EndAddress <= MaxMacAddress)
                    .Select(x => new
                    {
                        x.StartAddress,
                        x.EndAddress
                    })
                    .ToArrayAsync(cancellationToken);

                _enabledMacRanges = ranges
                    .Select(x => (Start: x.StartAddress, End: x.EndAddress))
                    .ToArray();
            }
            catch(Exception ex)
            {
                LastError = $"Не удалось загрузить разрешённые диапазоны MAC из БД: {ex.GetBaseException().Message}";
                _logger.LogError(ex, "{Error}", LastError);
                return;
            }

            if(_enabledMacRanges.Length == 0)
            {
                LastError = "L2-обнаружение не запущено: в MacAddressRanges нет включённых корректных диапазонов MAC.";
                _logger.LogWarning("{Error}", LastError);
                return;
            }

            _logger.LogInformation(
                "Loaded {RangeCount} enabled MAC address ranges for L2 discovery.",
                _enabledMacRanges.Length);

            // L2-захват запускается на всех активных поддерживаемых Ethernet/Wi-Fi интерфейсах.
            // Один физический адаптер может иметь несколько IPv4-адресов, поэтому группируем по Id.
            var adapters = _networkInterfaceService.GetInterfaces(includeInactive: false)
                .GroupBy(adapter => adapter.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => new CaptureAdapter(
                    group.First(),
                    group.Select(adapter => adapter.Address).Distinct().ToArray()))
                .ToArray();

            if(adapters.Length == 0)
            {
                LastError = "L2-обнаружение не запущено: нет активных Ethernet/Wi-Fi интерфейсов с IPv4-адресами.";
                _logger.LogWarning("{Error}", LastError);
                return;
            }

            var captureDevices = CaptureDeviceList.Instance;
            var usedCaptureDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var errors = new List<string>();

            foreach(var adapterInfo in adapters)
            {
                var adapter = adapterInfo.Primary;
                var captureDevice = FindCaptureDevice(adapter, captureDevices);
                if(captureDevice is null)
                {
                    errors.Add($"{adapter.Name}: интерфейс не найден в SharpPcap");
                    continue;
                }

                if(!usedCaptureDevices.Add(captureDevice.Name))
                    continue;

                try
                {
                    if(!TryParseMacAddress(adapter.MacAddress, out var localMacBytes))
                    {
                        errors.Add($"{adapter.Name}: некорректный MAC-адрес интерфейса");
                        continue;
                    }

                    var captureInterface = new CaptureInterfaceContext(
                        adapter.Name,
                        adapter.MacAddress,
                        localMacBytes,
                        adapterInfo.Addresses);

                    _captureLocalAddresses[captureDevice] = captureInterface;
                    captureDevice.OnPacketArrival += OnPacketArrival;
                    captureDevice.Open(DeviceModes.Promiscuous, 1000);
                    captureDevice.Filter = $"arp or udp dst port {AdlpdsPort}";
                    captureDevice.StartCapture();
                    _captureDevices.Add(captureDevice);

                    _logger.LogInformation(
                        "L2 discovery started on {Interface} (IPv4: {Addresses}, capture device {CaptureDevice}).",
                        adapter.Name,
                        string.Join(", ", adapterInfo.Addresses.Select(address => address.ToString())),
                        captureDevice.Name);
                }
                catch(Exception ex)
                {
                    try { captureDevice.StopCapture(); } catch { }
                    try { captureDevice.OnPacketArrival -= OnPacketArrival; } catch { }
                    try { captureDevice.Close(); } catch { }

                    errors.Add($"{adapter.Name}: {ex.GetBaseException().Message}");
                    _logger.LogWarning(
                        ex,
                        "Could not start L2 capture on interface {Interface}.",
                        adapter.Name);
                }
            }

            if(_captureDevices.Count == 0)
            {
                LastError = "Не удалось запустить L2-захват ни на одном интерфейсе. " +
                            string.Join("; ", errors);
                _logger.LogError("{Error}", LastError);
                return;
            }

            _logger.LogInformation(
                "L2 device discovery started on {CaptureCount} of {AdapterCount} active interfaces; MAC whitelist contains {RangeCount} ranges.",
                _captureDevices.Count,
                adapters.Length,
                _enabledMacRanges.Length);

            if(errors.Count > 0)
            {
                LastError = $"L2-захват запущен на {_captureDevices.Count} из {adapters.Length} интерфейсов. " +
                            string.Join("; ", errors);
                _logger.LogWarning("{Error}", LastError);
            }
        }
        finally
        {
            _sync.Release();
        }
    }

    /// <summary>
    /// Сопоставляет системный адаптер с устройством захвата SharpPcap.
    /// На Windows SharpPcap может использовать NPF-GUID в Name, а не имя адаптера.
    /// </summary>
    private static ICaptureDevice? FindCaptureDevice(
        NetworkInterfaceInfo adapter,
        CaptureDeviceList captureDevices)
    {
        var adapterId = adapter.Id.Trim('{', '}');

        return captureDevices.FirstOrDefault(device =>
                   string.Equals(device.Name, adapter.Name, StringComparison.OrdinalIgnoreCase))
               ?? captureDevices.FirstOrDefault(device =>
                   string.Equals(device.Description, adapter.Name, StringComparison.OrdinalIgnoreCase))
               ?? captureDevices.FirstOrDefault(device =>
                   string.Equals(device.Description, adapter.Description, StringComparison.OrdinalIgnoreCase))
               ?? (!string.IsNullOrWhiteSpace(adapterId)
                   ? captureDevices.FirstOrDefault(device =>
                       device.Name.Contains(adapterId, StringComparison.OrdinalIgnoreCase))
                   : null);
    }

    private void OnPacketArrival(object sender, PacketCapture capture)
    {
        try
        {
            if(sender is not ICaptureDevice captureDevice ||
               !_captureLocalAddresses.TryGetValue(captureDevice, out var captureInterface))
                return;

            var raw = capture.GetPacket().Data;

            // ARP нужен для разрешения временного IP, на который устройство
            // будет отправлять ответы конфигурационного протокола.
            if(TryReadArpFrame(raw, out var arpFrame))
            {
                HandleArpFrame(captureDevice, captureInterface, arpFrame);
                return;
            }

            if(!TryReadUdpFrame(
                   raw,
                   out var source,
                   out var destination,
                   out var sourcePort,
                   out var payload,
                   out var mac,
                   out var sourceMacValue))
                return;

            if(!IsAllowedMac(sourceMacValue))
                return;

            var packet = new BasePacket(payload);
            if(!packet.Correct)
                return;

            if(packet.Command == PacketCode.COMMAND_STATUS)
            {
                if(packet.Size < 36)
                    return;

                var status = new Status(packet.Payload);
                if(status.Uuid == Guid.Empty)
                    return;

                var deviceMacBytes = raw.AsSpan(6, 6).ToArray();
                var deviceKey = new DeviceKey(status.Uuid, status.Block);
                var endpoint = new IPEndPoint(source, sourcePort);

                // Зарегистрированный маршрут используется повторно.
                if(_deviceRoutes.TryGetValue(deviceKey, out var existingRoute) &&
                   existingRoute.DeviceAddress.Equals(source) &&
                   ReferenceEquals(existingRoute.CaptureDevice, captureDevice))
                {
                    _runtime.ReceiveDiscoveredPacket(endpoint, payload);
                    return;
                }

                // Не запускаем несколько параллельных ARP-проверок для одного блока.
                if(!_pendingDevices.TryAdd(deviceKey, 0))
                    return;

                _ = Task.Run(() => RegisterDiscoveredDeviceAsync(
                    deviceKey,
                    captureDevice,
                    captureInterface,
                    source,
                    sourcePort,
                    mac,
                    deviceMacBytes,
                    payload));

                return;
            }

            if((packet.Command == PacketCode.COMMAND_GET_PARAM ||
                packet.Command == PacketCode.COMMAND_SET_PARAM) &&
               packet.Flags.HasFlag(HeaderFlags.ADLPDS_HEADER_FLAG_RESPONSE))
            {
                var route = _deviceRoutes.Values.FirstOrDefault(item =>
                    item.DeviceAddress.Equals(source) &&
                    ReferenceEquals(item.CaptureDevice, captureDevice));

                if(route is not null && route.State.TrySelect(destination))
                {
                    _logger.LogInformation(
                        "L2 route source address selected: device={DeviceAddress}, localIp={LocalAddress}, interface={Interface}.",
                        source,
                        destination,
                        captureInterface.Name);
                }

                _logger.LogInformation(
                    "L2 ADL configuration response: ip={Address}, destination={LocalAddress}, port={Port}, command={Command}, tid={Tid}, bytes={Bytes}.",
                    source, destination, sourcePort, packet.Command, packet.Tid, payload.Length);

                _runtime.ReceiveDiscoveredPacket(new IPEndPoint(source, sourcePort), payload);
            }
        }
        catch(Exception ex)
        {
            _logger.LogDebug(ex, "Ignoring malformed Ethernet frame during ADL discovery.");
        }
    }

    /// <summary>
    /// Подбирает временный адрес, проверяет отсутствие конфликта через ARP
    /// и регистрирует L2-маршрут до передачи STATUS в ядро ADLPDS.
    /// </summary>
    private async Task RegisterDiscoveredDeviceAsync(
        DeviceKey deviceKey,
        ICaptureDevice captureDevice,
        CaptureInterfaceContext captureInterface,
        IPAddress deviceAddress,
        int devicePort,
        string deviceMac,
        byte[] deviceMacBytes,
        byte[] statusPayload)
    {
        try
        {
            if(!IsCaptureInterfaceActive(captureDevice, captureInterface))
                return;

            var localAddresses = await SelectTemporaryAddressesAsync(
                captureDevice,
                captureInterface,
                deviceAddress);

            if(!IsCaptureInterfaceActive(captureDevice, captureInterface))
                return;

            _runtime.RegisterDeviceMac(deviceKey.Uuid, deviceKey.Block, deviceMac);

            if(localAddresses.Length == 0)
            {
                _logger.LogError(
                    "Could not allocate a conflict-free temporary IPv4 address for L2 device {DeviceAddress} ({Mac}) on {Interface}.",
                    deviceAddress,
                    deviceMac,
                    captureInterface.Name);

                _runtime.ReceiveDiscoveredPacket(
                    new IPEndPoint(deviceAddress, devicePort),
                    statusPayload);
                return;
            }

            var routeState = new DeviceRouteState(localAddresses);
            _deviceRoutes[deviceKey] = new DeviceRouteRegistration(
                deviceAddress,
                routeState,
                captureDevice);

            _runtime.RegisterDeviceRoute(
                deviceAddress,
                localAddresses[0],
                captureInterface.Name,
                (endpoint, data) => SendL2UdpPacket(
                    captureDevice,
                    captureInterface.MacBytes,
                    deviceMacBytes,
                    routeState,
                    endpoint,
                    data));

            _logger.LogInformation(
                "L2 route registered: device={DeviceAddress}, temporaryAddressCandidates={CandidateCount}, preferredLocalIp={LocalAddress}, interface={Interface}, deviceMac={DeviceMac}.",
                deviceAddress,
                localAddresses.Length,
                localAddresses[0],
                captureInterface.Name,
                deviceMac);

            // Только теперь STATUS попадает в реестр: первый GET_PARAM уже
            // будет отправляться через созданный L2-маршрут.
            _runtime.ReceiveDiscoveredPacket(
                new IPEndPoint(deviceAddress, devicePort),
                statusPayload);
        }
        catch(Exception ex)
        {
            _logger.LogError(
                ex,
                "Could not register L2 route for device {DeviceAddress} ({Mac}).",
                deviceAddress,
                deviceMac);

            if(IsCaptureInterfaceActive(captureDevice, captureInterface))
            {
                _runtime.RegisterDeviceMac(deviceKey.Uuid, deviceKey.Block, deviceMac);
                _runtime.ReceiveDiscoveredPacket(
                    new IPEndPoint(deviceAddress, devicePort),
                    statusPayload);
            }
        }
        finally
        {
            _pendingDevices.TryRemove(deviceKey, out _);
        }
    }

    private bool IsCaptureInterfaceActive(
        ICaptureDevice captureDevice,
        CaptureInterfaceContext expected)
    {
        return _captureLocalAddresses.TryGetValue(captureDevice, out var current) &&
               ReferenceEquals(current, expected);
    }

    /// <summary>
    /// Формирует набор временных адресов внутри вложенных подсетей /30–/24,
    /// а также проверяет соседний адрес для возможной /31. Для каждого кандидата
    /// выполняется ARP conflict detection. Маска устройства заранее не предполагается.
    /// </summary>
    private async Task<IPAddress[]> SelectTemporaryAddressesAsync(
        ICaptureDevice captureDevice,
        CaptureInterfaceContext captureInterface,
        IPAddress deviceAddress)
    {
        if(deviceAddress.AddressFamily != AddressFamily.InterNetwork)
            return Array.Empty<IPAddress>();

        if(captureDevice is not IInjectionDevice injectionDevice)
            throw new NotSupportedException(
                $"SharpPcap device '{captureDevice.Name}' does not support ARP packet injection.");

        var candidates = GetTemporaryAddressCandidates(deviceAddress)
            .Where(candidate =>
            {
                var bytes = candidate.GetAddressBytes();
                return bytes[0] is not (0 or 127) &&
                       bytes[0] < 224 &&
                       !candidate.Equals(IPAddress.Broadcast) &&
                       !candidate.Equals(deviceAddress);
            })
            .Distinct()
            .ToArray();

        var accepted = new List<IPAddress>();
        var pending = new List<(
            IPAddress Address,
            (ICaptureDevice Device, IPAddress Address) Key,
            AddressProbe Probe)>();

        foreach(var candidate in candidates)
        {
            var key = (captureDevice, candidate);

            // Уже назначенный этому физическому интерфейсу IP можно использовать
            // без повторной ARP-проверки и обслуживать тем же L2-ответчиком.
            if(captureInterface.Addresses.Any(address => address.Equals(candidate)))
            {
                _reservedLocalAddresses.TryAdd(key, 0);
                _localArpAddresses[key] = captureInterface;
                accepted.Add(candidate);
                continue;
            }

            // Один и тот же виртуальный IP можно безопасно обслуживать на одном
            // интерфейсе для нескольких устройств: ARP-ответ всегда идёт с MAC сервера.
            if(_localArpAddresses.ContainsKey(key))
            {
                accepted.Add(candidate);
                continue;
            }

            if(!_reservedLocalAddresses.TryAdd(key, 0))
                continue;

            var probe = new AddressProbe();
            if(!_addressProbes.TryAdd(key, probe))
            {
                _reservedLocalAddresses.TryRemove(key, out _);
                continue;
            }

            pending.Add((candidate, key, probe));
        }

        try
        {
            // Все ARP-probe отправляются за один проход; конфликтующие адреса
            // отмечаются обработчиком входящих ARP-кадров.
            foreach(var item in pending)
            {
                var probeFrame = BuildArpProbeFrame(
                    captureInterface.MacBytes,
                    item.Address);

                injectionDevice.SendPacket(probeFrame.AsSpan());
            }

            // Повторные пробы уменьшают вероятность пропустить запоздавший ответ.
            await Task.Delay(100);

            foreach(var item in pending)
            {
                if(!item.Probe.Conflict.Task.IsCompleted)
                {
                    var probeFrame = BuildArpProbeFrame(
                        captureInterface.MacBytes,
                        item.Address);

                    injectionDevice.SendPacket(probeFrame.AsSpan());
                }
            }

            await Task.Delay(350);

            if(!IsCaptureInterfaceActive(captureDevice, captureInterface))
                return Array.Empty<IPAddress>();

            foreach(var item in pending)
            {
                if(item.Probe.Conflict.Task.IsCompleted)
                {
                    _reservedLocalAddresses.TryRemove(item.Key, out _);
                    continue;
                }

                _localArpAddresses[item.Key] = captureInterface;
                accepted.Add(item.Address);
            }
        }
        catch
        {
            foreach(var item in pending)
            {
                if(!_localArpAddresses.ContainsKey(item.Key))
                    _reservedLocalAddresses.TryRemove(item.Key, out _);
            }

            throw;
        }
        finally
        {
            foreach(var item in pending)
                _addressProbes.TryRemove(item.Key, out _);
        }

        var result = accepted.Distinct().ToArray();

        _logger.LogInformation(
            "Temporary IPv4 candidates passed ARP conflict detection for device {DeviceAddress}: {Candidates}.",
            deviceAddress,
            result.Length == 0
                ? "none"
                : string.Join(", ", result.Select(address => address.ToString())));

        return result;
    }

    /// <summary>
    /// Кандидаты вычисляются из IP самого устройства, а не из фиксированной сети.
    /// Для каждой вложенной сети выбираются два последних доступных адреса хоста.
    /// </summary>
    private static IEnumerable<IPAddress> GetTemporaryAddressCandidates(
        IPAddress deviceAddress)
    {
        var deviceValue = BinaryPrimitives.ReadUInt32BigEndian(
            deviceAddress.GetAddressBytes());
        var seen = new HashSet<uint>();

        for(var prefixLength = 30; prefixLength >= 24; prefixLength--)
        {
            var mask = uint.MaxValue << (32 - prefixLength);
            var network = deviceValue & mask;
            var broadcast = network | ~mask;
            var firstHost = network + 1;
            var lastHost = broadcast - 1;

            for(uint offset = 0; offset < 2; offset++)
            {
                if(lastHost < offset)
                    continue;

                var candidate = lastHost - offset;
                if(candidate < firstHost ||
                   candidate > lastHost ||
                   candidate == deviceValue ||
                   !seen.Add(candidate))
                    continue;

                var bytes = new byte[4];
                BinaryPrimitives.WriteUInt32BigEndian(bytes, candidate);
                yield return new IPAddress(bytes);
            }
        }

        // Для /31 оба адреса пары являются хостами. Для более широких подсетей
        // этот адрес может оказаться network/broadcast; ответ устройства покажет,
        // применим ли он на практике.
        var adjacent = deviceValue ^ 1u;
        if(adjacent != deviceValue && seen.Add(adjacent))
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, adjacent);
            yield return new IPAddress(bytes);
        }
    }

    private void HandleArpFrame(
        ICaptureDevice captureDevice,
        CaptureInterfaceContext captureInterface,
        ArpFrame arp)
    {
        if(arp.SenderMac.AsSpan().SequenceEqual(captureInterface.MacBytes))
            return;

        var senderMacValue = MacAddressToInt64(arp.SenderMac);

        // Ответ владельца адреса или параллельная ARP-probe означает конфликт.
        if(!arp.SenderAddress.Equals(IPAddress.Any) &&
           _addressProbes.TryGetValue((captureDevice, arp.SenderAddress), out var ownerProbe))
        {
            ownerProbe.Conflict.TrySetResult(true);
        }

        if(arp.Operation == 1 &&
           arp.SenderAddress.Equals(IPAddress.Any) &&
           _addressProbes.TryGetValue((captureDevice, arp.TargetAddress), out var targetProbe))
        {
            targetProbe.Conflict.TrySetResult(true);
        }

        // Gratuitous ARP объявляет собственный адрес устройства; это не запрос
        // разрешения нашего временного IP.
        if(arp.Operation == 1 &&
           arp.SenderAddress.Equals(arp.TargetAddress))
            return;

        if(arp.Operation != 1 || !IsAllowedMac(senderMacValue))
            return;

        // Отвечаем только известным ADL-устройствам и только за временные IP,
        // зарегистрированные на этом интерфейсе.
        if(!_localArpAddresses.ContainsKey((captureDevice, arp.TargetAddress)))
            return;

        if(captureDevice is not IInjectionDevice injectionDevice)
            return;

        var reply = BuildArpReplyFrame(
            captureInterface.MacBytes,
            arp.SenderMac,
            arp.TargetAddress,
            arp.SenderAddress);

        injectionDevice.SendPacket(reply.AsSpan());

        _logger.LogDebug(
            "L2 ARP reply: interface={Interface}, temporaryIp={TemporaryIp}, requester={RequesterIp}, requesterMac={RequesterMac}.",
            captureInterface.Name,
            arp.TargetAddress,
            arp.SenderAddress,
            string.Join(":", arp.SenderMac.Select(value => value.ToString("X2"))));
    }

    private static byte[] BuildArpProbeFrame(
        byte[] sourceMac,
        IPAddress targetAddress)
    {
        var frame = new byte[60];
        frame.AsSpan(0, 6).Fill(0xFF);
        sourceMac.CopyTo(frame, 6);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(12, 2), 0x0806);

        var arp = frame.AsSpan(14, 28);
        BinaryPrimitives.WriteUInt16BigEndian(arp.Slice(0, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(arp.Slice(2, 2), 0x0800);
        arp[4] = 6;
        arp[5] = 4;
        BinaryPrimitives.WriteUInt16BigEndian(arp.Slice(6, 2), 1);
        sourceMac.AsSpan().CopyTo(arp.Slice(8, 6));
        // Sender protocol address 0.0.0.0 — стандартная ARP-probe.
        targetAddress.GetAddressBytes().AsSpan().CopyTo(arp.Slice(24, 4));

        return frame;
    }

    private static byte[] BuildArpReplyFrame(
        byte[] sourceMac,
        byte[] destinationMac,
        IPAddress sourceAddress,
        IPAddress destinationAddress)
    {
        var frame = new byte[60];
        destinationMac.CopyTo(frame, 0);
        sourceMac.CopyTo(frame, 6);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(12, 2), 0x0806);

        var arp = frame.AsSpan(14, 28);
        BinaryPrimitives.WriteUInt16BigEndian(arp.Slice(0, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(arp.Slice(2, 2), 0x0800);
        arp[4] = 6;
        arp[5] = 4;
        BinaryPrimitives.WriteUInt16BigEndian(arp.Slice(6, 2), 2);
        sourceMac.AsSpan().CopyTo(arp.Slice(8, 6));
        sourceAddress.GetAddressBytes().AsSpan().CopyTo(arp.Slice(14, 4));
        destinationMac.AsSpan().CopyTo(arp.Slice(18, 6));
        destinationAddress.GetAddressBytes().AsSpan().CopyTo(arp.Slice(24, 4));

        return frame;
    }

    private static bool TryReadArpFrame(byte[] frame, out ArpFrame arpFrame)
    {
        arpFrame = null!;

        if(frame.Length < 14)
            return false;

        var offset = 14;
        var etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(12, 2));

        while(etherType is 0x8100 or 0x88A8)
        {
            if(frame.Length < offset + 4)
                return false;

            etherType = BinaryPrimitives.ReadUInt16BigEndian(
                frame.AsSpan(offset + 2, 2));
            offset += 4;
        }

        if(etherType != 0x0806 || frame.Length < offset + 28)
            return false;

        var arp = frame.AsSpan(offset, 28);
        if(BinaryPrimitives.ReadUInt16BigEndian(arp.Slice(0, 2)) != 1 ||
           BinaryPrimitives.ReadUInt16BigEndian(arp.Slice(2, 2)) != 0x0800 ||
           arp[4] != 6 ||
           arp[5] != 4)
            return false;

        var operation = BinaryPrimitives.ReadUInt16BigEndian(arp.Slice(6, 2));
        if(operation is not 1 and not 2)
            return false;

        arpFrame = new ArpFrame(
            operation,
            arp.Slice(8, 6).ToArray(),
            new IPAddress(arp.Slice(14, 4)),
            new IPAddress(arp.Slice(24, 4)));

        return true;
    }

    private static long MacAddressToInt64(byte[] macAddress)
    {
        long value = 0;
        foreach(var part in macAddress)
            value = (value << 8) | part;
        return value;
    }

    /// <summary>
    /// Отправляет ADLPDS UDP-пакет как Ethernet-кадр на MAC-адрес обнаруженного устройства.
    /// Исходный UDP-порт остаётся штатным 20000, поэтому ответ поступает на основной
    /// UDP-приёмник ADL, а не на временный порт отдельного сокета.
    /// </summary>
    private bool SendL2UdpPacket(
        ICaptureDevice captureDevice,
        byte[] sourceMac,
        byte[] destinationMac,
        DeviceRouteState routeState,
        IPEndPoint destination,
        byte[] payload)
    {
        try
        {
            if(captureDevice is not IInjectionDevice injectionDevice)
                throw new NotSupportedException(
                    $"SharpPcap device '{captureDevice.Name}' does not support packet injection.");

            var selectedAddress = routeState.SelectedLocalAddress;
            if(selectedAddress is not null)
            {
                SendL2UdpPacketFromAddress(
                    injectionDevice,
                    sourceMac,
                    destinationMac,
                    selectedAddress,
                    destination,
                    payload);
                return true;
            }

            var packet = new BasePacket(payload);
            var isInitialConfigRead =
                packet.Correct &&
                packet.Command == PacketCode.COMMAND_GET_PARAM &&
                !packet.Flags.HasFlag(HeaderFlags.ADLPDS_HEADER_FLAG_RESPONSE);

            if(!isInitialConfigRead)
            {
                var preferredAddress = routeState.CandidateAddresses[0];
                SendL2UdpPacketFromAddress(
                    injectionDevice,
                    sourceMac,
                    destinationMac,
                    preferredAddress,
                    destination,
                    payload);
                return true;
            }

            // Первый GET_PARAM последовательно пробует свободные адреса.
            // Как только ответ придёт на один из них, этот адрес закрепится
            // за маршрутом, а следующие команды будут отправляться только с него.
            if(!routeState.TryBeginProbe())
                return true;

            _ = Task.Run(async () =>
            {
                try
                {
                    foreach(var candidate in routeState.GetCandidateAddresses())
                    {
                        if(routeState.SelectedLocalAddress is not null ||
                           !_captureLocalAddresses.ContainsKey(captureDevice))
                            break;

                        SendL2UdpPacketFromAddress(
                            injectionDevice,
                            sourceMac,
                            destinationMac,
                            candidate,
                            destination,
                            payload);

                        await Task.Delay(200);
                    }

                    if(routeState.SelectedLocalAddress is null)
                    {
                        _logger.LogWarning(
                            "No temporary source address received a GET_PARAM response from {Destination}. Tried: {Candidates}.",
                            destination,
                            string.Join(", ", routeState.CandidateAddresses.Select(address => address.ToString())));
                    }
                }
                catch(Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Temporary source-address probing failed for {Destination}.",
                        destination);
                }
                finally
                {
                    routeState.EndProbe();
                }
            });

            return true;
        }
        catch(Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Could not send ADLPDS packet via L2 interface to {Destination}.",
                destination);
            return false;
        }
    }

    private static void SendL2UdpPacketFromAddress(
        IInjectionDevice injectionDevice,
        byte[] sourceMac,
        byte[] destinationMac,
        IPAddress sourceAddress,
        IPEndPoint destination,
        byte[] payload)
    {
        var frame = BuildUdpEthernetFrame(
            sourceMac,
            destinationMac,
            sourceAddress,
            destination,
            payload);

        injectionDevice.SendPacket(frame.AsSpan());
    }

    /// <summary>
    /// Формирует Ethernet + IPv4 + UDP кадр с исходным UDP-портом ADL.
    /// </summary>
    private static byte[] BuildUdpEthernetFrame(
        byte[] sourceMac,
        byte[] destinationMac,
        IPAddress sourceAddress,
        IPEndPoint destination,
        byte[] payload)
    {
        const int ethernetHeaderLength = 14;
        const int ipHeaderLength = 20;
        const int udpHeaderLength = 8;

        if(sourceMac.Length != 6 || destinationMac.Length != 6)
            throw new ArgumentException("Ethernet MAC address must contain 6 bytes.");

        if(sourceAddress.AddressFamily != AddressFamily.InterNetwork ||
           destination.Address.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("Only IPv4 L2 routes are supported.");

        var ipLength = ipHeaderLength + udpHeaderLength + payload.Length;
        if(ipLength > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(payload), "UDP payload is too large.");

        var frame = new byte[ethernetHeaderLength + ipLength];

        destinationMac.CopyTo(frame, 0);
        sourceMac.CopyTo(frame, 6);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(12, 2), 0x0800);

        var ip = frame.AsSpan(ethernetHeaderLength, ipHeaderLength);
        ip[0] = 0x45;
        ip[1] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(ip.Slice(2, 2), (ushort)ipLength);
        BinaryPrimitives.WriteUInt16BigEndian(
            ip.Slice(4, 2),
            unchecked((ushort)Interlocked.Increment(ref _ipIdentification)));
        BinaryPrimitives.WriteUInt16BigEndian(ip.Slice(6, 2), 0x4000);
        ip[8] = 64;
        ip[9] = 17;
        sourceAddress.GetAddressBytes().AsSpan().CopyTo(ip.Slice(12, 4));
        destination.Address.GetAddressBytes().AsSpan().CopyTo(ip.Slice(16, 4));
        BinaryPrimitives.WriteUInt16BigEndian(ip.Slice(10, 2), CalculateIpv4Checksum(ip));

        var udp = frame.AsSpan(ethernetHeaderLength + ipHeaderLength, udpHeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(udp.Slice(0, 2), AdlpdsPort);
        BinaryPrimitives.WriteUInt16BigEndian(udp.Slice(2, 2), (ushort)destination.Port);
        BinaryPrimitives.WriteUInt16BigEndian(udp.Slice(4, 2), (ushort)(udpHeaderLength + payload.Length));
        // Для UDP/IPv4 нулевой checksum допустим.
        BinaryPrimitives.WriteUInt16BigEndian(udp.Slice(6, 2), 0);
        payload.CopyTo(frame, ethernetHeaderLength + ipHeaderLength + udpHeaderLength);

        return frame;
    }

    private static ushort CalculateIpv4Checksum(ReadOnlySpan<byte> header)
    {
        uint sum = 0;

        for(var offset = 0; offset < header.Length; offset += 2)
            sum += BinaryPrimitives.ReadUInt16BigEndian(header.Slice(offset, 2));

        while((sum >> 16) != 0)
            sum = (sum & 0xFFFF) + (sum >> 16);

        return (ushort)~sum;
    }

    private static bool TryParseMacAddress(string value, out byte[] address)
    {
        address = Array.Empty<byte>();
        if(string.IsNullOrWhiteSpace(value))
            return false;

        try
        {
            var parts = value.Replace('-', ':').Split(':');
            if(parts.Length != 6)
                return false;

            address = parts.Select(part => Convert.ToByte(part, 16)).ToArray();
            return address.Length == 6;
        }
        catch
        {
            address = Array.Empty<byte>();
            return false;
        }
    }

    private bool IsAllowedMac(long macAddress)
    {
        var ranges = _enabledMacRanges;
        return ranges.Any(range =>
            macAddress >= range.Start &&
            macAddress <= range.End);
    }

    private static bool TryReadUdpFrame(
        byte[] frame,
        out IPAddress sourceAddress,
        out IPAddress destinationAddress,
        out int sourcePort,
        out byte[] payload,
        out string sourceMac,
        out long sourceMacValue)
    {
        sourceAddress = IPAddress.None;
        destinationAddress = IPAddress.None;
        sourcePort = 0;
        payload = Array.Empty<byte>();
        sourceMac = string.Empty;
        sourceMacValue = 0;

        if(frame.Length < 14)
            return false;

        var macBytes = frame.AsSpan(6, 6);
        sourceMac = string.Join(":", macBytes.ToArray().Select(value => value.ToString("X2")));

        foreach(var value in macBytes)
            sourceMacValue = (sourceMacValue << 8) | value;

        var offset = 14;
        var etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(12, 2));

        // Поддержка одного или нескольких VLAN-тегов 802.1Q / 802.1ad.
        while(etherType is 0x8100 or 0x88A8)
        {
            if(frame.Length < offset + 4)
                return false;
            etherType = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(offset + 2, 2));
            offset += 4;
        }

        if(etherType != 0x0800 || frame.Length < offset + 20)
            return false;

        var versionAndLength = frame[offset];
        if((versionAndLength >> 4) != 4)
            return false;

        var ipHeaderLength = (versionAndLength & 0x0F) * 4;
        if(ipHeaderLength < 20 || frame.Length < offset + ipHeaderLength + 8)
            return false;

        if(frame[offset + 9] != 17) // UDP
            return false;

        var fragment = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(offset + 6, 2));
        if((fragment & 0x1FFF) != 0)
            return false;

        var totalLength = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(offset + 2, 2));
        if(totalLength < ipHeaderLength + 8 || frame.Length < offset + totalLength)
            return false;

        sourceAddress = new IPAddress(frame.AsSpan(offset + 12, 4));
        destinationAddress = new IPAddress(frame.AsSpan(offset + 16, 4));
        var udpOffset = offset + ipHeaderLength;
        sourcePort = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(udpOffset, 2));
        var destinationPort = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(udpOffset + 2, 2));
        var udpLength = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(udpOffset + 4, 2));

        if(destinationPort != AdlpdsPort || udpLength < 8 || udpLength > totalLength - ipHeaderLength)
            return false;

        payload = frame.AsSpan(udpOffset + 8, udpLength - 8).ToArray();
        return payload.Length >= 12;
    }

    private void StopCapture()
    {
        var devices = _captureDevices.ToArray();
        _captureDevices.Clear();

        _localArpAddresses.Clear();
        _addressProbes.Clear();
        _reservedLocalAddresses.Clear();
        _pendingDevices.Clear();
        _deviceRoutes.Clear();

        foreach(var device in devices)
        {
            _captureLocalAddresses.TryRemove(device, out _);

            try
            {
                device.StopCapture();
            }
            catch(Exception ex)
            {
                _logger.LogDebug(ex, "Error while stopping L2 packet capture on {Device}.", device.Name);
            }

            try
            {
                device.OnPacketArrival -= OnPacketArrival;
                device.Close();
            }
            catch(Exception ex)
            {
                _logger.LogDebug(ex, "Error while closing L2 capture device {Device}.", device.Name);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        StopCapture();
        _sync.Dispose();
    }
}
