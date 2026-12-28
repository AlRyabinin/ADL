using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ADL.Server.Services;
using AdlpLib.Core;
using AdlpLib.Core.Packet;
using AdlpLib.Core.Packet.Config;
using AdlpLib.Core.Packet.Status;
using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore;
using SharpPcap;

namespace Adl.Server.Services.Network;

/// <summary>
/// Обнаруживает ADL-устройства по Ethernet-кадрам и активным запросам к разрешённым MAC.
/// Полученные STATUS-пакеты передаются в штатное ядро ADLPDS.
/// Ответы на GET_PARAM(DeviceNetIP) сопоставляются с MAC и TID сканирующего запроса.
/// </summary>
public sealed class L2DeviceDiscoveryService : IHostedService, IDisposable
{
    private const int AdlpdsPort = 20000;
    private const long MaxMacAddress = 0xFFFFFFFFFFFFL;

    // 100 запросов/с на интерфейс: полный проход по двум диапазонам из 8192 MAC
    // занимает около 82 секунд и не создаёт резкого всплеска UDP-трафика.
    private const int MacDiscoveryProbeIntervalMilliseconds = 10;
    private const int MacDiscoveryPendingTimeoutSeconds = 5;
    private static readonly TimeSpan MacDiscoveryRepeatInterval = TimeSpan.FromMinutes(5);
    private static int _ipIdentification;

    private readonly record struct DeviceKey(Guid Uuid, int Block);

    private readonly record struct MacProbeKey(
        ICaptureDevice CaptureDevice,
        long MacAddress,
        ushort Tid);

    private sealed record PendingMacProbe(DateTimeOffset ExpiresAt);

    private sealed record MacDiscoveryResult(
        IPAddress Address,
        DateTimeOffset LastSeen);

    private sealed record CaptureAdapter(NetworkInterfaceInfo Primary);

    private sealed record CaptureInterfaceContext(
        string Name,
        string MacAddress,
        byte[] MacBytes);

    private sealed record DeviceRouteRegistration(
        IPAddress DeviceAddress,
        ICaptureDevice CaptureDevice);

    private readonly NetworkSettingsStore _settingsStore;
    private readonly NetworkInterfaceService _networkInterfaceService;
    private readonly AdlRuntimeService _runtime;
    private readonly IDbContextFactory<AdlpDbContext> _dbContextFactory;
    private readonly SemaphoreSlim _sync = new(1, 1);

    private readonly List<ICaptureDevice> _captureDevices = new();
    private readonly ConcurrentDictionary<ICaptureDevice, CaptureInterfaceContext> _captureLocalAddresses = new();
    private readonly ConcurrentDictionary<DeviceKey, byte> _pendingDevices = new();
    private readonly ConcurrentDictionary<DeviceKey, DeviceRouteRegistration> _deviceRoutes = new();
    private readonly ConcurrentDictionary<MacProbeKey, PendingMacProbe> _pendingMacProbes = new();
    private readonly ConcurrentDictionary<(ICaptureDevice Device, long MacAddress), MacDiscoveryResult>
        _macDiscoveryResults = new();
    private CancellationTokenSource? _macDiscoveryCancellation;
    private Task? _macDiscoveryTask;
    private int _nextMacDiscoveryTid = 0x4000;
    private (long Start, long End)[] _enabledMacRanges = Array.Empty<(long Start, long End)>();

    /// <summary>Последняя ошибка запуска L2-захвата.</summary>
    public string? LastError { get; private set; }

    public L2DeviceDiscoveryService(
        NetworkSettingsStore settingsStore,
        NetworkInterfaceService networkInterfaceService,
        AdlRuntimeService runtime,
        IDbContextFactory<AdlpDbContext> dbContextFactory)
    {
        _settingsStore = settingsStore;
        _networkInterfaceService = networkInterfaceService;
        _runtime = runtime;
        _dbContextFactory = dbContextFactory;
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
                return;
            }

            if(_enabledMacRanges.Length == 0)
            {
                LastError = "L2-обнаружение не запущено: в MacAddressRanges нет включённых корректных диапазонов MAC.";
                return;
            }


            // L2-захват запускается на всех активных поддерживаемых Ethernet/Wi-Fi интерфейсах.
            // Один физический адаптер может иметь несколько IPv4-адресов, поэтому группируем по Id.
            var adapters = _networkInterfaceService.GetInterfaces(includeInactive: false)
                .GroupBy(adapter => adapter.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => new CaptureAdapter(group.First()))
                .ToArray();

            if(adapters.Length == 0)
            {
                LastError = "L2-обнаружение не запущено: нет активных Ethernet/Wi-Fi интерфейсов с IPv4-адресами.";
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
                        localMacBytes);

                    _captureLocalAddresses[captureDevice] = captureInterface;
                    captureDevice.OnPacketArrival += OnPacketArrival;
                    captureDevice.Open(DeviceModes.Promiscuous, 1000);
                    captureDevice.Filter = $"udp dst port {AdlpdsPort}";
                    captureDevice.StartCapture();
                    _captureDevices.Add(captureDevice);

                }
                catch(Exception ex)
                {
                    try { captureDevice.StopCapture(); } catch { }
                    try { captureDevice.OnPacketArrival -= OnPacketArrival; } catch { }
                    try { captureDevice.Close(); } catch { }

                    errors.Add($"{adapter.Name}: {ex.GetBaseException().Message}");
                }
            }

            if(_captureDevices.Count == 0)
            {
                LastError = "Не удалось запустить L2-захват ни на одном интерфейсе. " +
                            string.Join("; ", errors);
                return;
            }


            StartActiveMacDiscovery();

            if(errors.Count > 0)
            {
                LastError = $"L2-захват запущен на {_captureDevices.Count} из {adapters.Length} интерфейсов. " +
                            string.Join("; ", errors);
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

            // Ответ на активный MAC-запрос не передаётся в ядро:
            // его TID принадлежит сканеру, а не ADLPDS Configurator.
            if(packet.Command == PacketCode.COMMAND_GET_PARAM &&
               packet.Flags.HasFlag(HeaderFlags.ADLPDS_HEADER_FLAG_RESPONSE) &&
               TryHandleMacDiscoveryResponse(
                   captureDevice,
                   captureInterface,
                   raw.AsSpan(6, 6).ToArray(),
                   sourceMacValue,
                   packet))
            {
                return;
            }

            if(packet.Command == PacketCode.COMMAND_STATUS)
            {
                if(packet.Size < 36)
                    return;

                if(!_macDiscoveryResults.TryGetValue(
                       (captureDevice, sourceMacValue),
                       out var discovery) ||
                   !discovery.Address.Equals(source) ||
                   DateTimeOffset.UtcNow - discovery.LastSeen > TimeSpan.FromMinutes(10))
                    return;

                var status = new Status(packet.Payload);
                if(status.Uuid == Guid.Empty)
                    return;

                var deviceMacBytes = raw.AsSpan(6, 6).ToArray();
                var deviceKey = new DeviceKey(status.Uuid, status.Block);
                var endpoint = new IPEndPoint(source, sourcePort);

                if(_deviceRoutes.TryGetValue(deviceKey, out var existingRoute) &&
                   existingRoute.DeviceAddress.Equals(source) &&
                   ReferenceEquals(existingRoute.CaptureDevice, captureDevice))
                {
                    _runtime.ReceiveDiscoveredPacket(endpoint, payload);
                    return;
                }

                if(!_pendingDevices.TryAdd(deviceKey, 0))
                    return;

                RegisterDiscoveredDevice(
                    deviceKey,
                    captureDevice,
                    captureInterface,
                    source,
                    sourcePort,
                    mac,
                    deviceMacBytes,
                    payload);

                return;
            }

            if((packet.Command == PacketCode.COMMAND_GET_PARAM ||
                packet.Command == PacketCode.COMMAND_SET_PARAM) &&
               packet.Flags.HasFlag(HeaderFlags.ADLPDS_HEADER_FLAG_RESPONSE))
            {
                var routeExists = _deviceRoutes.Values.Any(item =>
                    item.DeviceAddress.Equals(source) &&
                    ReferenceEquals(item.CaptureDevice, captureDevice));

                if(routeExists)
                    _runtime.ReceiveDiscoveredPacket(
                        new IPEndPoint(source, sourcePort),
                        payload);
            }
        }
        catch
        {
            // Некорректные и посторонние Ethernet-кадры игнорируются.
        }
    }

    private bool IsCaptureInterfaceActive(
        ICaptureDevice captureDevice,
        CaptureInterfaceContext expected)
    {
        return _captureLocalAddresses.TryGetValue(captureDevice, out var current) &&
               ReferenceEquals(current, expected);
    }

    private static long MacAddressToInt64(byte[] macAddress)
    {
        long value = 0;
        foreach(var part in macAddress)
            value = (value << 8) | part;
        return value;
    }

    private void RegisterDiscoveredDevice(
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

            if(!_macDiscoveryResults.TryGetValue(
                   (captureDevice, MacAddressToInt64(deviceMacBytes)),
                   out var discovery) ||
               !discovery.Address.Equals(deviceAddress))
                return;

            _runtime.RegisterDeviceMac(deviceKey.Uuid, deviceKey.Block, deviceMac);

            _deviceRoutes[deviceKey] = new DeviceRouteRegistration(
                deviceAddress,
                captureDevice);

            _runtime.RegisterDeviceRoute(
                deviceAddress,
                (endpoint, data) => SendL2UdpPacket(
                    captureDevice,
                    captureInterface.MacBytes,
                    deviceMacBytes,
                    endpoint,
                    data));

            _runtime.ReceiveDiscoveredPacket(
                new IPEndPoint(deviceAddress, devicePort),
                statusPayload);
        }
        finally
        {
            _pendingDevices.TryRemove(deviceKey, out _);
        }
    }

    private void StartActiveMacDiscovery()
    {
        if(_enabledMacRanges.Length == 0 || _captureDevices.Count == 0)
            return;

        var devices = _captureDevices.ToArray();
        var cancellation = new CancellationTokenSource();

        _macDiscoveryCancellation = cancellation;
        _macDiscoveryTask = Task.Run(
            () => RunActiveMacDiscoveryAsync(devices, cancellation.Token),
            CancellationToken.None);
    }

    private async Task RunActiveMacDiscoveryAsync(
        ICaptureDevice[] captureDevices,
        CancellationToken cancellationToken)
    {
        try
        {
            while(!cancellationToken.IsCancellationRequested)
            {
                // Каждый физический интерфейс сканируется независимо.
                // Это позволяет сразу проверить enp6s0, не дожидаясь полного
                // прохода по диапазонам на предыдущем интерфейсе.
                var scans = captureDevices
                    .Select(captureDevice => ScanCaptureDeviceAsync(
                        captureDevice,
                        cancellationToken))
                    .ToArray();

                await Task.WhenAll(scans);
                await Task.Delay(MacDiscoveryRepeatInterval, cancellationToken);
            }
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested)
        {
            // Нормальное завершение при смене режима или остановке службы.
        }
    }

    private async Task ScanCaptureDeviceAsync(
        ICaptureDevice captureDevice,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if(!_captureLocalAddresses.TryGetValue(captureDevice, out var captureInterface))
            return;

        if(captureDevice is not IInjectionDevice injectionDevice)
        {
            return;
        }

        try
        {
            await ScanMacRangesAsync(
                captureDevice,
                injectionDevice,
                captureInterface,
                cancellationToken);
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
        }
    }

    /// <summary>
    /// Последовательно отправляет GET_PARAM(DeviceNetIP) на каждый unicast MAC
    /// из включённых диапазонов БД. Скорость ограничивается до 100 кадров/с
    /// на интерфейс; ответ сопоставляется отдельно по MAC и TID.
    /// </summary>
    private async Task ScanMacRangesAsync(
        ICaptureDevice captureDevice,
        IInjectionDevice injectionDevice,
        CaptureInterfaceContext captureInterface,
        CancellationToken cancellationToken)
    {
        long sentCount = 0;

        foreach(var range in _enabledMacRanges)
        {
            cancellationToken.ThrowIfCancellationRequested();


            for(var macValue = range.Start; macValue <= range.End; macValue++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var destinationMac = MacAddressFromInt64(macValue);

                // Групповые Ethernet-адреса не являются адресами отдельных устройств.
                if((destinationMac[0] & 0x01) != 0 ||
                   destinationMac.All(value => value == 0))
                    continue;

                var tid = NextMacDiscoveryTid();
                var key = new MacProbeKey(captureDevice, macValue, tid);
                var pending = new PendingMacProbe(
                    DateTimeOffset.UtcNow.AddSeconds(MacDiscoveryPendingTimeoutSeconds));

                if(!_pendingMacProbes.TryAdd(key, pending))
                    continue;

                try
                {
                    var requestPayload = BuildDeviceNetIpGetParamRequest(tid);
                    var frame = BuildUdpEthernetFrame(
                        captureInterface.MacBytes,
                        destinationMac,
                        IPAddress.Any,
                        new IPEndPoint(IPAddress.Broadcast, AdlpdsPort),
                        requestPayload);

                    injectionDevice.SendPacket(frame.AsSpan());
                    sentCount++;
                }
                catch(Exception ex)
                {
                    _pendingMacProbes.TryRemove(key, out _);
                    return;
                }

                if((sentCount & 0x7F) == 0)
                    RemoveExpiredMacProbes();

                await Task.Delay(
                    MacDiscoveryProbeIntervalMilliseconds,
                    cancellationToken);
            }
        }

        RemoveExpiredMacProbes();

    }

    private bool TryHandleMacDiscoveryResponse(
        ICaptureDevice captureDevice,
        CaptureInterfaceContext captureInterface,
        byte[] sourceMacBytes,
        long sourceMacValue,
        BasePacket packet)
    {
        var key = new MacProbeKey(
            captureDevice,
            sourceMacValue,
            unchecked((ushort)packet.Tid));

        if(!_pendingMacProbes.TryGetValue(key, out var pending))
            return false;

        _pendingMacProbes.TryRemove(key, out _);

        if(pending.ExpiresAt < DateTimeOffset.UtcNow)
            return true;

        var data = packet.Payload;
        var expectedId = new ParamDataId(
            ObjectCode.PARAM_OBJECT_DEVICE,
            0,
            0,
            ParamCode.DeviceNetIP).getPacket();

        if(data.Length != 14 ||
           BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0, 2)) != 1 ||
           !data.AsSpan(2, expectedId.Length).SequenceEqual(expectedId))
            return true;

        var value = new ParamDataValue(data.AsSpan(2 + expectedId.Length).ToArray());

        if(value.getLength() != 6 ||
           value.DataSize != 6 ||
           value.DataType != ParamDataType.PARAM_DATA_TYPE_U32)
            return true;

        var addressBytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(addressBytes, value.GetU32Value());
        var deviceAddress = new IPAddress(addressBytes);

        var firstOctet = addressBytes[0];
        if(deviceAddress.Equals(IPAddress.Any) ||
           deviceAddress.Equals(IPAddress.Broadcast) ||
           firstOctet == 127 ||
           firstOctet >= 224)
            return true;

        _macDiscoveryResults[(captureDevice, sourceMacValue)] =
            new MacDiscoveryResult(deviceAddress, DateTimeOffset.UtcNow);

        // Запрашиваем STATUS немедленно, чтобы получить UUID и номер блока,
        // необходимые для регистрации устройства в штатном ядре ADLPDS.
        try
        {
            if(captureDevice is IInjectionDevice injectionDevice)
            {
                var statusRequest = new BasePacket(
                    (byte)PacketCode.COMMAND_GET_STATUS,
                    new GetStatusRequest().getPayload())
                {
                    Tid = NextMacDiscoveryTid()
                };

                var frame = BuildUdpEthernetFrame(
                    captureInterface.MacBytes,
                    sourceMacBytes,
                    IPAddress.Any,
                    new IPEndPoint(IPAddress.Broadcast, AdlpdsPort),
                    statusRequest.getPacket());

                injectionDevice.SendPacket(frame.AsSpan());
            }
        }
        catch
        {
            // Периодический STATUS устройства будет обработан при его поступлении.
        }

        return true;
    }

    private void RemoveExpiredMacProbes()
    {
        var now = DateTimeOffset.UtcNow;

        foreach(var item in _pendingMacProbes)
        {
            if(item.Value.ExpiresAt <= now)
                _pendingMacProbes.TryRemove(item.Key, out _);
        }
    }

    private ushort NextMacDiscoveryTid()
    {
        while(true)
        {
            var tid = unchecked((ushort)Interlocked.Increment(ref _nextMacDiscoveryTid));
            if(tid != 0)
                return tid;
        }
    }

    private static byte[] BuildDeviceNetIpGetParamRequest(ushort tid)
    {
        // ParamDataRequestList: Count=1, ParamDataId(Device, Index=0, DeviceNetIP=3).
        var id = new ParamDataId(
            ObjectCode.PARAM_OBJECT_DEVICE,
            0,
            0,
            ParamCode.DeviceNetIP);

        var payload = new byte[2 + id.getLength()];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(0, 2), 1);
        id.getPacket().CopyTo(payload, 2);

        var packet = new BasePacket((byte)PacketCode.COMMAND_GET_PARAM, payload)
        {
            Tid = tid
        };

        return packet.getPacket();
    }

    private static byte[] MacAddressFromInt64(long value)
    {
        var address = new byte[6];

        for(var index = address.Length - 1; index >= 0; index--)
        {
            address[index] = (byte)(value & 0xFF);
            value >>= 8;
        }

        return address;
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
        IPEndPoint destination,
        byte[] payload)
    {
        if(captureDevice is not IInjectionDevice injectionDevice)
            return false;

        try
        {
            // Не назначаем серверу IP из подсети устройства.
            // Кадр адресуется по MAC устройства, а исходный IPv4 остаётся 0.0.0.0.
            // Ответы ADL поступают на Ethernet broadcast и принимаются L2-захватом.
            var frame = BuildUdpEthernetFrame(
                sourceMac,
                destinationMac,
                IPAddress.Any,
                new IPEndPoint(IPAddress.Broadcast, destination.Port),
                payload);

            injectionDevice.SendPacket(frame.AsSpan());
            return true;
        }
        catch
        {
            return false;
        }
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
        var scanCancellation = _macDiscoveryCancellation;
        var scanTask = _macDiscoveryTask;
        _macDiscoveryCancellation = null;
        _macDiscoveryTask = null;

        if(scanCancellation is not null)
        {
            scanCancellation.Cancel();

            if(scanTask is null)
                scanCancellation.Dispose();
            else
                _ = scanTask.ContinueWith(
                    _ => scanCancellation.Dispose(),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
        }

        var devices = _captureDevices.ToArray();
        _captureDevices.Clear();

        _pendingMacProbes.Clear();
        _macDiscoveryResults.Clear();
        _pendingDevices.Clear();
        _deviceRoutes.Clear();

        foreach(var device in devices)
        {
            _captureLocalAddresses.TryRemove(device, out _);

            try
            {
                device.StopCapture();
            }
            catch
            {
            }

            try
            {
                device.OnPacketArrival -= OnPacketArrival;
                device.Close();
            }
            catch(Exception ex)
            {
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
