using System.Net;
using System.Net.NetworkInformation;

namespace Adl.Server.Services.Network;

/// <summary>
/// Содержит информацию о сетевом интерфейсе и его IPv4-адресе.
/// Используется для отображения доступных интерфейсов в веб-интерфейсе ADL.
/// </summary>
public sealed class NetworkInterfaceInfo
{
    /// <summary>
    /// Идентификатор сетевого интерфейса в операционной системе.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Имя сетевого интерфейса.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Описание сетевого интерфейса.
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// MAC-адрес сетевого интерфейса.
    /// </summary>
    public string MacAddress { get; init; } = string.Empty;

    /// <summary>
    /// Состояние сетевого интерфейса.
    /// </summary>
    public OperationalStatus Status { get; init; }

    /// <summary>
    /// Тип сетевого интерфейса.
    /// </summary>
    public NetworkInterfaceType Type { get; init; }

    /// <summary>
    /// IPv4-адрес интерфейса.
    /// </summary>
    public IPAddress Address { get; init; } = IPAddress.None;

    /// <summary>
    /// Маска подсети IPv4.
    /// </summary>
    public IPAddress SubnetMask { get; init; } = IPAddress.None;

    /// <summary>
    /// Возвращает строковое представление IPv4-адреса.
    /// </summary>
    public string AddressText => Address.ToString();

    /// <summary>
    /// Возвращает строковое представление маски подсети.
    /// </summary>
    public string SubnetMaskText => SubnetMask.ToString();

    /// <summary>
    /// Возвращает признак доступности интерфейса.
    /// </summary>
    public bool IsOperational => Status == OperationalStatus.Up;
}
