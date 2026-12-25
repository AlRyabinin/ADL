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

    /// <summary>
    /// Ранее выбранный интерфейс L2-захвата. Сохраняется для совместимости
    /// со старыми файлами настроек; теперь L2 использует все активные интерфейсы.
    /// </summary>
    public string? DiscoveryInterface { get; set; }

    /// <summary>
    /// Возвращает признак автоматической привязки UDP-ядра ко всем сетевым интерфейсам.
    /// </summary>
    public bool IsAutomatic =>
        string.Equals(IPv4Address, "0.0.0.0", StringComparison.Ordinal) &&
        string.IsNullOrWhiteSpace(InterfaceId);

    /// <summary>
    /// Возвращает признак того, что сетевые настройки заданы.
    /// Для автоматического режима InterfaceId не требуется.
    /// </summary>
    public bool IsConfigured =>
        IsAutomatic ||
        (!string.IsNullOrWhiteSpace(InterfaceId) &&
         !string.IsNullOrWhiteSpace(IPv4Address));
}
