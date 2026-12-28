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

    private readonly NetworkSettingsStore _settingsStore;
    private readonly NetworkInterfaceService _networkInterfaceService;
    private readonly AdlRuntimeService _runtime;
    private readonly IDbContextFactory<AdlpDbContext> _dbContextFactory;
    private readonly ILogger<L2DeviceDiscoveryService> _logger;
    private readonly SemaphoreSlim _sync = new(1, 1);

    private readonly List<ICaptureDevice> _captureDevices = new();
    private readonly ConcurrentDictionary<ICaptureDevice, (IPAddress Address, string Name, string MacAddress)> _captureLocalAddresses = new();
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
                .Select(group => group.First())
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

            foreach(var adapter in adapters)
            {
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
                    _captureLocalAddresses[captureDevice] = (adapter.Address, adapter.Name, adapter.MacAddress);
                    captureDevice.OnPacketArrival += OnPacketArrival;
                    captureDevice.Open(DeviceModes.Promiscuous, 1000);
                    captureDevice.Filter = $"udp dst port {AdlpdsPort}";
                    captureDevice.StartCapture();
                    _captureDevices.Add(captureDevice);

                    _logger.LogInformation(
                        "L2 device discovery started on {Interface} ({Address}, capture device {CaptureDevice}).",
                        adapter.Name,
                        adapter.AddressText,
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
            if(!TryReadUdpFrame(
                   raw,
                   out var source,
                   out var sourcePort,
                   out var payload,
                   out var mac,
                   out var sourceMacValue))
                return;

            // Проверяем именно MAC источника Ethernet-кадра.
            // Пакеты от устройств вне включённых диапазонов не попадают в ADLPDS.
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

                var localMacText = captureInterface.MacAddress;
                if(!TryParseMacAddress(localMacText, out var localMacBytes))
                {
                    _logger.LogWarning(
                        "Cannot register L2 route for {Address}: interface {Interface} has no valid MAC address ({MacAddress}).",
                        source, captureInterface.Name, localMacText);
                    return;
                }

                // Исходный MAC берём непосредственно из Ethernet-кадра.
                // Это позволяет отправить UDP-запрос устройству напрямую, не полагаясь
                // на IP-маршрут и ARP шлюза для неизвестной подсети.
                var deviceMacBytes = raw.AsSpan(6, 6).ToArray();

                _logger.LogInformation(
                    "L2 ADL device discovered: ip={Address}, port={Port}, mac={Mac}, uuid={Uuid}, block={Block}, interface={Interface}, localIp={LocalAddress}.",
                    source, sourcePort, mac, status.Uuid, status.Block, captureInterface.Name, captureInterface.Address);

                _runtime.RegisterDeviceMac(status.Uuid, status.Block, mac);
                _runtime.RegisterDeviceRoute(
                    source,
                    captureInterface.Address,
                    captureInterface.Name,
                    (endpoint, data) => SendL2UdpPacket(
                        captureDevice,
                        localMacBytes,
                        deviceMacBytes,
                        captureInterface.Address,
                        endpoint,
                        data));

                _runtime.ReceiveDiscoveredPacket(new IPEndPoint(source, sourcePort), payload);
                return;
            }

            // Ответы на GET_PARAM/SET_PARAM также могут прийти по Ethernet.
            // Передаём их в то же ядро ADLPDS, что и обычные UDP-пакеты.
            if((packet.Command == PacketCode.COMMAND_GET_PARAM ||
                packet.Command == PacketCode.COMMAND_SET_PARAM) &&
               packet.Flags.HasFlag(HeaderFlags.ADLPDS_HEADER_FLAG_RESPONSE))
            {
                _logger.LogInformation(
                    "L2 ADL configuration response: ip={Address}, port={Port}, command={Command}, tid={Tid}, bytes={Bytes}.",
                    source, sourcePort, packet.Command, packet.Tid, payload.Length);

                _runtime.ReceiveDiscoveredPacket(new IPEndPoint(source, sourcePort), payload);
            }
        }
        catch(Exception ex)
        {
            _logger.LogDebug(ex, "Ignoring malformed Ethernet frame during ADL discovery.");
        }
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
        IPAddress sourceAddress,
        IPEndPoint destination,
        byte[] payload)
    {
        try
        {
            var frame = BuildUdpEthernetFrame(
                sourceMac,
                destinationMac,
                sourceAddress,
                destination,
                payload);

            if(captureDevice is not IInjectionDevice injectionDevice)
                throw new NotSupportedException(
                    $"SharpPcap device '{captureDevice.Name}' does not support packet injection.");

            injectionDevice.SendPacket(frame.AsSpan());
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
        out int sourcePort,
        out byte[] payload,
        out string sourceMac,
        out long sourceMacValue)
    {
        sourceAddress = IPAddress.None;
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
