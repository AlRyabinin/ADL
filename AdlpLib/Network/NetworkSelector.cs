using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Net;

using Extension.IP;

namespace Network
{
    public static class NetworkSelector
    {
        /// <summary>
        /// Список сетевых интерфейсов
        /// </summary>
        /// <returns></returns>
        public static List<NetworkInterface> getInterfaces()
        {
            List<NetworkInterface> Interfaces = new List<NetworkInterface>();
            Interfaces.Add(new NetworkInterface(IPAddress.Any, IPAddress.Any, "Автоматически"));

            // Адреса берём у сетевых адаптеров: в Linux Dns.GetHostAddresses(Dns.GetHostName())
            // обычно возвращает только 127.0.1.1 из /etc/hosts и не содержит адрес в локальной сети.
            var seen = new HashSet<string>();
            try
            {
                foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if(nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up ||
                       nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                        continue;

                    foreach (var U in nic.GetIPProperties().UnicastAddresses)
                    {
                        var A = U.Address;
                        if(A.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && seen.Add(A.ToString()))
                            Interfaces.Add(new NetworkInterface(A, IPAddress.Any, A.ToString()));
                    }
                }
            }
            catch
            {
                // Запасной вариант: прежний способ через DNS.
                foreach (IPAddress A in Dns.GetHostAddresses(Dns.GetHostName()))
                {
                    if(A.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && seen.Add(A.ToString()))
                        Interfaces.Add(new NetworkInterface(A, IPAddress.Any, A.ToString()));
                }
            }

            return Interfaces;
        }


        /// <summary>
        /// Дефолтный интерфейс
        /// </summary>
        /// <returns></returns>
        public static NetworkInterface getDefaultInterface()
        {
            return new NetworkInterface(IPAddress.Any, IPAddress.Any, "Автоматически");
        }

        /// <summary>
        /// Интерфейс по IP
        /// </summary>
        /// <returns></returns>
        public static NetworkInterface getInterface(string IP, string Mask)
        {
            return new NetworkInterface(IPAddress.Parse(IP), IPAddress.Parse(Mask), IP);
        }

        /// <summary>
        /// Есть ли подобный интерфейс
        /// </summary>
        /// <param name="IP"></param>
        /// <returns></returns>
        public static bool HasSuchInterface(string IP)
        {
            var Ifs = getInterfaces();

            foreach (var I in Ifs)
            {
                if (I.Address.ToString().CompareTo(IP) == 0) return true;
            }

            return false;
        }
    }
}
