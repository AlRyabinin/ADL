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

        private sealed record DeviceRoute(
            IPAddress LocalAddress,
            string InterfaceName,
            Func<IPEndPoint, byte[], bool> Send);

        /// <summary>Маршруты и отправители Ethernet для устройств, обнаруженных по L2.</summary>
        private readonly ConcurrentDictionary<IPAddress, DeviceRoute> mDeviceRoutes =
            new ConcurrentDictionary<IPAddress, DeviceRoute>();

        /// <summary>
        /// Регистрирует прямой Ethernet-отправитель для устройства, обнаруженного по L2.
        /// Отправитель формирует Ethernet/IP/UDP кадр с MAC-адресом устройства назначения.
        /// </summary>
        public void RegisterDeviceRoute(
            IPAddress DeviceAddress,
            IPAddress LocalAddress,
            string InterfaceName,
            Func<IPEndPoint, byte[], bool> Send)
        {
            if(DeviceAddress == null || LocalAddress == null || Send == null ||
               DeviceAddress.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
               LocalAddress.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
               LocalAddress.Equals(IPAddress.Any))
                return;

            mDeviceRoutes[DeviceAddress] = new DeviceRoute(
                LocalAddress,
                InterfaceName ?? string.Empty,
                Send);

            DiagnosticLog?.Invoke($"L2 route registered: device={DeviceAddress}, local={LocalAddress}, interface={InterfaceName}.");
        }

        /// <summary>
        /// Удаляет маршруты L2 при остановке захвата или смене режима обнаружения.
        /// </summary>
        public void ClearDeviceRoutes()
        {
            mDeviceRoutes.Clear();
            DiagnosticLog?.Invoke("L2 device routes cleared.");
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
                var endpoint = new IPEndPoint(ip, port);
                DiagnosticLog?.Invoke($"UDP TX via raw L2 route: destination={endpoint}, interface={route.InterfaceName}, preferredSourceCandidate={route.LocalAddress}:{mU.getPort()}, bytes={Data?.Length ?? 0}.");

                bool sent;
                try
                {
                    sent = route.Send(endpoint, Data);
                }
                catch(Exception ex)
                {
                    DiagnosticLog?.Invoke($"UDP TX exception via raw L2 route: destination={endpoint}, interface={route.InterfaceName}, error={ex.GetBaseException().Message}.");
                    return false;
                }

                if(!sent)
                    DiagnosticLog?.Invoke($"UDP TX FAILED via raw L2 route: destination={endpoint}, interface={route.InterfaceName}.");
                else
                    DiagnosticLog?.Invoke($"UDP TX accepted by raw L2 sender: destination={endpoint}, interface={route.InterfaceName}.");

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
