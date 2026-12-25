using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ADL.Server.Services;
using AdlpLib.Core;
using AdlpLib.Core.Packet;
using AdlpLib.Core.Packet.Status;
using SharpPcap;

namespace Adl.Server.Services.Network;

/// <summary>
/// Пассивно обнаруживает ADL-устройства по Ethernet-кадрам.
/// Полученный UDP payload передаётся в штатное ядро ADLPDS.
/// </summary>
public sealed class L2DeviceDiscoveryService : IHostedService, IDisposable
{
    private const int AdlpdsPort = 20000;
    private readonly NetworkSettingsStore _settingsStore;
    private readonly AdlRuntimeService _runtime;
    private readonly ILogger<L2DeviceDiscoveryService> _logger;
    private readonly SemaphoreSlim _sync = new(1, 1);
    private ICaptureDevice? _captureDevice;

    /// <summary>Последняя ошибка запуска L2-захвата.</summary>
    public string? LastError { get; private set; }

    public L2DeviceDiscoveryService(
        NetworkSettingsStore settingsStore,
        AdlRuntimeService runtime,
        ILogger<L2DeviceDiscoveryService> logger)
    {
        _settingsStore = settingsStore;
        _runtime = runtime;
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
            LastError = null;

            if(settings.DiscoveryMode == DeviceDiscoveryMode.Udp)
            {
                _logger.LogInformation("Device discovery mode: UDP.");
                return;
            }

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
                _logger.LogInformation("L2 device discovery started on {Interface}.", interfaceName);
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
            if(!TryReadUdpFrame(raw, out var source, out var sourcePort, out var payload, out var mac))
                return;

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

    private static bool TryReadUdpFrame(
        byte[] frame,
        out IPAddress sourceAddress,
        out int sourcePort,
        out byte[] payload,
        out string sourceMac)
    {
        sourceAddress = IPAddress.None;
        sourcePort = 0;
        payload = Array.Empty<byte>();
        sourceMac = string.Empty;

        if(frame.Length < 14)
            return false;

        sourceMac = string.Join(":", frame.Skip(6).Take(6).Select(value => value.ToString("X2")));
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
