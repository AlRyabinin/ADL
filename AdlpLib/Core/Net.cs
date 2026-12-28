using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Network;

namespace AdlpLib.Core
{
    public class Net
    {
        /// <summary>
        /// На каком интерфейсе работаем
        /// </summary>
        private NetworkInterface mInterface;

        /// <summary>
        /// Сокет
        /// </summary>
        private UDP mU;

        /// <summary>
        /// Привязанное устройство
        /// </summary>
        private Core mCore = null;

        /// <summary>
        /// Определяет, разрешено ли регистрировать новые устройства по входящим UDP STATUS.
        /// При L2-обнаружении STATUS поступает в ядро через Ethernet-захват.
        /// </summary>
        public bool AcceptUdpStatusPackets { get; set; } = true;

        /// <summary>Получатель диагностических сообщений сетевого транспорта.</summary>
        public Action<string>? DiagnosticLog { get; set; }

        /// <summary>Локальные адреса интерфейсов, через которые обнаружены устройства.</summary>
        private readonly ConcurrentDictionary<IPAddress, (IPAddress LocalAddress, string InterfaceName)> mDeviceRoutes =
            new ConcurrentDictionary<IPAddress, (IPAddress LocalAddress, string InterfaceName)>();

        /// <summary>
        /// Регистрирует локальный интерфейс для адреса устройства, обнаруженного по L2.
        /// </summary>
        public void RegisterDeviceRoute(IPAddress DeviceAddress, IPAddress LocalAddress, string InterfaceName)
        {
            if(DeviceAddress == null || LocalAddress == null ||
               DeviceAddress.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
               LocalAddress.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
               LocalAddress.Equals(IPAddress.Any))
                return;

            mDeviceRoutes[DeviceAddress] = (LocalAddress, InterfaceName ?? string.Empty);
            DiagnosticLog?.Invoke($"L2 route registered: device={DeviceAddress}, local={LocalAddress}, interface={InterfaceName}.");
        }

        /// <summary>
        /// Получить свой адрес
        /// </summary>
        public IPAddress IP => mInterface.Address;

        public Net(NetworkInterface I)
        {
            mInterface = I;
        }

        /// <summary>
        /// Приём пакета
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void mU_onPacketReceive(object sender, UDPPacketEventArgs e)
        {
            if (IsMyOwn(e.Sender.Address, e.Sender.Port))
                return;

            try
            {
                var packet = new AdlpLib.Core.Packet.BasePacket(e.Packet);
                DiagnosticLog?.Invoke(
                    $"UDP RX {e.Sender}, bytes={e.Packet?.Length ?? 0}, command={packet.Command}, tid={packet.Tid}, flags={packet.Flags}");
            }
            catch(Exception ex)
            {
                DiagnosticLog?.Invoke($"UDP RX {e.Sender}, bytes={e.Packet?.Length ?? 0}, packet parse error: {ex.Message}");
            }

            // В чистом L2-режиме UDP STATUS не должен добавлять устройство в реестр.
            // Остальные UDP-пакеты продолжают поступать в ядро для обмена с уже найденными устройствами.
            if (!AcceptUdpStatusPackets && IsUdpStatusDiscoveryPacket(e.Packet))
                return;

            mCore?.ReceiveUDP(e.Sender, e.Packet);
        }

        /// <summary>
        /// Проверяет, содержит ли UDP-пакет STATUS напрямую или внутри PROXY_DATA.
        /// Такие пакеты в L2-only режиме должны поступать в ядро только через Ethernet-захват.
        /// </summary>
        private static bool IsUdpStatusDiscoveryPacket(byte[] packetData)
        {
            if (packetData == null || packetData.Length < 12)
                return false;

            var packet = new AdlpLib.Core.Packet.BasePacket(packetData);

            if (packet.Command == PacketCode.COMMAND_STATUS)
                return true;

            if (packet.Command != PacketCode.COMMAND_PROXY_DATA || !packet.Correct)
                return false;

            var proxyPayload = packet.Payload;
            if (proxyPayload.Length < AdlpLib.Core.Packet.Proxy.ProxiedData.HeaderSize +
                                      AdlpLib.Core.Packet.BasePacket.HeaderSize)
                return false;

            var proxiedData = new AdlpLib.Core.Packet.Proxy.ProxiedData(proxyPayload);

            if (proxiedData.Size < AdlpLib.Core.Packet.BasePacket.HeaderSize ||
                proxyPayload.Length != AdlpLib.Core.Packet.Proxy.ProxiedData.HeaderSize + proxiedData.Size)
                return false;

            var proxiedPacket = proxiedData.Payload;
            return proxiedPacket.Correct &&
                   proxiedPacket.Command == PacketCode.COMMAND_STATUS;
        }

        /// <summary>
        /// Регистрируем ядро
        /// </summary>
        /// <param name="C">указатель на объект ядра</param>
        public void RegisterCore(Core C)
        {
            mCore = C;
        }

        /// <summary>
        /// Привязать порт
        /// </summary>
        /// <param name="Port">желаемый порт</param>
        /// <returns>true, если успешно</returns>
        public bool BindPort(int Port)
        {
            if(mU == null)
            {
                mU = new UDPSocket(mInterface, Port);
                if (mU.Bound)
                {
                    mU.onPacketReceive += mU_onPacketReceive;

                    return true;
                }
                else
                    mU = null;
            }

            return false;
        }

        /// <summary>
        /// Отвязать порт
        /// </summary>
        public void UnbindPort()
        {
            if (mU == null)
                return;

            var socket = mU;
            mU = null;

            socket.onPacketReceive -= mU_onPacketReceive;
            socket.Unbind();
        }

        /// <summary>
        /// Привязан ли порт
        /// </summary>
        /// <returns></returns>
        public bool IsBinded() => (mU != null);

        /// <summary>
        /// Проверка IP и порта, не является ли он адресом этого устройства
        /// </summary>
        /// <param name="ip">IP-адрес</param>
        /// <param name="port">порт</param>
        /// <returns>true, если порт и адрес этого устройства</returns>
        private bool IsMyOwn(IPAddress ip, int port)
        {
            return IsBinded() && (mU.getIP() == ip) && (mU.getPort() == port);
        }

        /// <summary>
        /// Отправка данных по заданному IP
        /// </summary>
        /// <param name="ip">адрес назначения</param>
        /// <param name="port">порт назначения</param>
        /// <param name="Data">данные</param>
        public bool Send(IPAddress ip, int port, byte[] Data)
        {
            if(mU == null)
            {
                DiagnosticLog?.Invoke($"UDP TX failed: socket is not bound; destination={ip}:{port}.");
                return false;
            }

            if(mDeviceRoutes.TryGetValue(ip, out var route))
            {
                DiagnosticLog?.Invoke($"UDP TX via L2 route: destination={ip}:{port}, interface={route.InterfaceName}, source={route.LocalAddress}, bytes={Data?.Length ?? 0}.");
                var sent = mU.SendFrom(route.LocalAddress, route.InterfaceName, new IPEndPoint(ip, port), Data);
                if(!sent)
                    DiagnosticLog?.Invoke($"UDP TX FAILED via L2 route: destination={ip}:{port}, interface={route.InterfaceName}, source={route.LocalAddress}.");
                return sent;
            }

            DiagnosticLog?.Invoke($"UDP TX via default socket: destination={ip}:{port}, bytes={Data?.Length ?? 0}.");
            mU.Send(ip, port, Data);
            return true;
        }

        /// <summary>
        /// Отправка данных по заданному IP
        /// </summary>
        /// <param name="ip">адрес назначения</param>
        /// <param name="port">порт назначения</param>
        /// <param name="Data">данные</param>
        public bool Send(int port, byte[] Data)
        {
            mU?.Send(port, Data);
            return true;
        }
    }
}
