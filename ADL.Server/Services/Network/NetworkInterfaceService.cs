using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Adl.Server.Services.Network;

/// <summary>
/// Предоставляет информацию о сетевых интерфейсах компьютера.
/// </summary>
public sealed class NetworkInterfaceService
{
    private static readonly string[] ExcludedAdapterMarkers =
    {
        "BLUETOOTH",
        "PERSONAL AREA NETWORK",
        "WI-FI DIRECT",
        "WIFI DIRECT",
        "VPN",
        "TUNNEL",
        "WIREGUARD",
        "WINTUN",
        "OPENVPN",
        "PLANETVPN",
        "TAILSCALE",
        "ZEROTIER"
    };

    /// <summary>
    /// Возвращает список сетевых интерфейсов, имеющих IPv4-адрес.
    /// </summary>
    /// <param name="includeInactive">Если true, включает отключённые интерфейсы.</param>
    public IReadOnlyList<NetworkInterfaceInfo> GetInterfaces(bool includeInactive = true)
    {
        var result = new List<NetworkInterfaceInfo>();

        foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            // Оставляем Ethernet/Wi-Fi и обычные виртуальные Ethernet-адаптеры.
            if (networkInterface.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                networkInterface.NetworkInterfaceType != NetworkInterfaceType.Wireless80211)
            {
                continue;
            }

            if (IsExcludedAdapter(networkInterface))
                continue;

            if (!includeInactive && networkInterface.OperationalStatus != OperationalStatus.Up)
                continue;

            IPInterfaceProperties properties;

            try
            {
                properties = networkInterface.GetIPProperties();
            }
            catch (NetworkInformationException)
            {
                continue;
            }

            foreach (var unicastAddress in properties.UnicastAddresses)
            {
                var address = unicastAddress.Address;

                if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address))
                    continue;

                // Пропускаем автоматически назначенные IPv4 link-local адреса 169.254.x.x.
                var addressBytes = address.GetAddressBytes();
                if (addressBytes[0] == 169 && addressBytes[1] == 254)
                    continue;

                result.Add(new NetworkInterfaceInfo
                {
                    Id = networkInterface.Id,
                    Name = networkInterface.Name,
                    Description = networkInterface.Description,
                    MacAddress = FormatMacAddress(networkInterface),
                    Status = networkInterface.OperationalStatus,
                    Type = networkInterface.NetworkInterfaceType,
                    Address = address,
                    SubnetMask = unicastAddress.IPv4Mask
                });
            }
        }

        return result
            .OrderByDescending(x => x.IsOperational)
            .ThenBy(x => x.Name)
            .ThenBy(x => x.AddressText)
            .ToArray();
    }

    /// <summary>
    /// Находит сетевой интерфейс по идентификатору и IPv4-адресу.
    /// </summary>
    public NetworkInterfaceInfo? Find(string interfaceId, string ipv4Address)
    {
        return GetInterfaces().FirstOrDefault(x =>
            string.Equals(x.Id, interfaceId, StringComparison.Ordinal) &&
            string.Equals(x.AddressText, ipv4Address, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Проверяет, существует ли указанный интерфейс и IPv4-адрес.
    /// </summary>
    public bool IsAvailable(NetworkSettings settings)
    {
        if (!settings.IsConfigured)
            return false;

        if (settings.IsAutomatic)
            return GetInterfaces(includeInactive: false).Count > 0;

        return Find(settings.InterfaceId!, settings.IPv4Address!) is { IsOperational: true };
    }

    /// <summary>
    /// Проверяет, не является ли адаптер Bluetooth, Wi-Fi Direct или VPN-интерфейсом.
    /// </summary>
    private static bool IsExcludedAdapter(NetworkInterface networkInterface)
    {
        var adapterName = $"{networkInterface.Name} {networkInterface.Description}";

        return ExcludedAdapterMarkers.Any(marker =>
            adapterName.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Форматирует MAC-адрес сетевого интерфейса.
    /// </summary>
    private static string FormatMacAddress(NetworkInterface networkInterface)
    {
        var bytes = networkInterface.GetPhysicalAddress().GetAddressBytes();

        if (bytes.Length == 0)
            return string.Empty;

        return string.Join(":", bytes.Select(x => x.ToString("X2")));
    }
}
