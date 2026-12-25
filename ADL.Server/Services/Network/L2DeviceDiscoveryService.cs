using System.Buffers.Binary;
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

    private readonly NetworkSettingsStore _settingsStore;
    private readonly AdlRuntimeService _runtime;
    private readonly IDbContextFactory<AdlpDbContext> _dbContextFactory;
    private readonly ILogger<L2DeviceDiscoveryService> _logger;
    private readonly SemaphoreSlim _sync = new(1, 1);

    private ICaptureDevice? _captureDevice;
    private (long Start, long End)[] _enabledMacRanges = Array.Empty<(long Start, long End)>();

    /// <summary>Последняя ошибка запуска L2-захвата.</summary>
    public string? LastError { get; private set; }

    public L2DeviceDiscoveryService(
        NetworkSettingsStore settingsStore,
        AdlRuntimeService runtime,
        IDbContextFactory<AdlpDbContext> dbContextFactory,
        ILogger<L2DeviceDiscoveryService> logger)
    {
        _settingsStore = settingsStore;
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

            var interfaceName = settings.DiscoveryInterface;
            if(string.IsNullOrWhiteSpace(interfaceName))
            {
                LastError = "Для L2-обнаружения не выбран сетевой интерфейс.";
                _logger.LogError("{Error}", LastError);
                return;
            }

            var captureDevice = FindCaptureDevice(interfaceName);

            if(captureDevice is null)
            {
                LastError = $"Интерфейс {interfaceName} не найден библиотекой SharpPcap.";
                _logger.LogError("{Error}", LastError);
                return;
            }

            try
            {
                captureDevice.OnPacketArrival += OnPacketArrival;
                captureDevice.Open(DeviceModes.Promiscuous, 1000);
                captureDevice.Filter = $"udp dst port {AdlpdsPort}";
                captureDevice.StartCapture();
                _captureDevice = captureDevice;
                _logger.LogInformation(
                    "L2 device discovery started on {Interface}; MAC whitelist contains {RangeCount} ranges.",
                    interfaceName,
                    _enabledMacRanges.Length);
            }
            catch(Exception ex)
            {
                try { captureDevice.OnPacketArrival -= OnPacketArrival; captureDevice.Close(); } catch { }
                LastError = $"Не удалось запустить L2-захват на {interfaceName}: {ex.GetBaseException().Message}. Проверьте libpcap и права на захват пакетов.";
                _logger.LogError(ex, "{Error}", LastError);
            }
        }
        finally
        {
            _sync.Release();
        }
    }

    /// <summary>
    /// Сопоставляет имя системного адаптера с устройством захвата SharpPcap.
    /// На Windows SharpPcap обычно использует NPF-GUID в Name, а не имя адаптера.
    /// </summary>
    private static ICaptureDevice? FindCaptureDevice(string interfaceName)
    {
        var adapters = NetworkInterface.GetAllNetworkInterfaces();
        var adapter = adapters.FirstOrDefault(item =>
            string.Equals(item.Name, interfaceName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.Description, interfaceName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.Id, interfaceName, StringComparison.OrdinalIgnoreCase));

        string? adapterId = adapter?.Id.Trim('{', '}');
        return CaptureDeviceList.Instance.FirstOrDefault(device =>
            string.Equals(device.Name, interfaceName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(device.Description, interfaceName, StringComparison.OrdinalIgnoreCase) ||
            (adapter is not null &&
             (string.Equals(device.Description, adapter.Name, StringComparison.OrdinalIgnoreCase) ||
              string.Equals(device.Description, adapter.Description, StringComparison.OrdinalIgnoreCase))) ||
            (!string.IsNullOrWhiteSpace(adapterId) &&
             device.Name.Contains(adapterId, StringComparison.OrdinalIgnoreCase)));
    }

    private void OnPacketArrival(object sender, PacketCapture capture)
    {
        try
        {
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
            {
                _logger.LogTrace(
                    "Ignoring ADL discovery packet from MAC {Mac}: address is outside enabled MacAddressRanges.",
                    mac);
                return;
            }

            var packet = new BasePacket(payload);
            if(packet.Command != PacketCode.COMMAND_STATUS || packet.Size < 36)
                return;

            var status = new Status(packet.Payload);
            if(status.Uuid == Guid.Empty)
                return;

            _runtime.RegisterDeviceMac(status.Uuid, status.Block, mac);
            _runtime.ReceiveDiscoveredPacket(new IPEndPoint(source, sourcePort), payload);
        }
        catch(Exception ex)
        {
            _logger.LogDebug(ex, "Ignoring malformed Ethernet frame during ADL discovery.");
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
        var device = _captureDevice;
        _captureDevice = null;
        if(device is null)
            return;

        try
        {
            device.StopCapture();
            device.OnPacketArrival -= OnPacketArrival;
            device.Close();
        }
        catch(Exception ex)
        {
            _logger.LogDebug(ex, "Error while stopping L2 packet capture.");
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        StopCapture();
        _sync.Dispose();
    }
}
