namespace Adl.Server.Services.Network;

/// <summary>
/// Режим обнаружения ADL-устройств.
/// </summary>
public enum DeviceDiscoveryMode
{
    /// <summary>Только стандартное обнаружение UDP.</summary>
    Udp = 0,

    /// <summary>Обнаружение Ethernet-кадров на канальном уровне.</summary>
    L2 = 1,

    /// <summary>Одновременное использование UDP и L2.</summary>
    Both = 2
}

/// <summary>
/// Содержит настройки сетевого интерфейса и обнаружения ADL.
/// </summary>
public sealed class NetworkSettings
{
    /// <summary>Идентификатор выбранного сетевого интерфейса.</summary>
    public string? InterfaceId { get; set; }

    /// <summary>IPv4-адрес, на котором работают сетевые службы ADL.</summary>
    public string? IPv4Address { get; set; }

    /// <summary>Режим обнаружения устройств. По умолчанию сохраняется UDP.</summary>
    public DeviceDiscoveryMode DiscoveryMode { get; set; } = DeviceDiscoveryMode.Udp;

    /// <summary>Имя Ethernet-интерфейса для L2-захвата.</summary>
    public string? DiscoveryInterface { get; set; }

    /// <summary>Возвращает признак того, что интерфейс выбран.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(InterfaceId) &&
        !string.IsNullOrWhiteSpace(IPv4Address);
}
