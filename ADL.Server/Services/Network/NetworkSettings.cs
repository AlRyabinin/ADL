
namespace Adl.Server.Services.Network;

/// <summary>
/// Содержит настройки сетевого интерфейса, используемого ADL.
/// </summary>
public sealed class NetworkSettings
{
    /// <summary>
    /// Идентификатор выбранного сетевого интерфейса.
    /// </summary>
    public string? InterfaceId { get; set; }

    /// <summary>
    /// IPv4-адрес, на котором должны работать сетевые службы ADL.
    /// </summary>
    public string? IPv4Address { get; set; }

    /// <summary>
    /// Возвращает признак того, что интерфейс выбран.
    /// </summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(InterfaceId) &&
        !string.IsNullOrWhiteSpace(IPv4Address);
}
