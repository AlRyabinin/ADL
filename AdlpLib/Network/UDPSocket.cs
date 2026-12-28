using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;

using Extension.IP;

namespace Network
{
    public class UDPSocket : UDP
    {
        private UdpState mState = null;
        private UdpClient mUDP;
        private IPEndPoint[] mBroadcast = Array.Empty<IPEndPoint>();
        private readonly Dictionary<IPAddress, UdpState> mInterfaceSockets = new Dictionary<IPAddress, UdpState>();
        private object Locker = new object();

        /// <summary>
        /// Привязался ли порт
        /// </summary>
        public override bool Bound => mUDP != null;

        public UDPSocket(NetworkInterface I, int Port)
            : base (I, Port)
        {
            BindClient(I.Address, Port);
        }

        private class UdpState
        {
            public IPEndPoint e;
            public UdpClient u;
            public bool StopRequest = false;

            public UdpState(IPEndPoint E, UdpClient C)
            {
                e = E;
                u = C;
            }
        }

        /// <summary>
        /// Адресный пакет
        /// </summary>
        /// <param name="EP"></param>
        /// <param name="Packet"></param>
        public override void Send(IPEndPoint EP, byte[] Packet)
        {
            try
            {
                mUDP.Send(Packet, Packet.Length, EP);
            }
            catch (Exception E)
            { 
                Debug.WriteLine($"UDP Socket send error: {E}");
            }
        }

        /// <summary>
        /// Отправляет пакет через UDP-сокет, привязанный к указанному локальному адресу.
        /// Отдельный ephemeral-порт позволяет получать ответы устройства без изменения
        /// основного сокета ADLPDS, который продолжает слушать штатный порт.
        /// </summary>
        public override bool SendFrom(IPAddress LocalAddress, string InterfaceName, IPEndPoint EP, byte[] Packet)
        {
            if(LocalAddress == null || EP == null || Packet == null)
                return false;

            UdpState state;

            try
            {
                lock(Locker)
                {
                    if(!mInterfaceSockets.TryGetValue(LocalAddress, out state))
                    {
                        UdpClient client = new UdpClient(AddressFamily.InterNetwork);

                        try
                        {
                            client.EnableBroadcast = true;

                            // Сначала пытаемся жёстко привязать сокет к физическому
                            // интерфейсу. В Linux SO_BINDTODEVICE может быть запрещён
                            // политиками контейнера/службы; в этом случае продолжаем
                            // работу с привязкой к локальному IPv4, а не теряем запрос.
                            if(OperatingSystem.IsLinux() &&
                               !string.IsNullOrWhiteSpace(InterfaceName))
                            {
                                try
                                {
                                    byte[] deviceName = Encoding.UTF8.GetBytes(InterfaceName + "\0");
                                    client.Client.SetSocketOption(
                                        SocketOptionLevel.Socket,
                                        (SocketOptionName)25, // SO_BINDTODEVICE
                                        deviceName);
                                }
                                catch(Exception bindException)
                                {
                                    Debug.WriteLine(
                                        $"SO_BINDTODEVICE failed for {InterfaceName}: {bindException.Message}. " +
                                        "Continuing with local IPv4 binding.");
                                }
                                Debug.WriteLine($"UDP socket interface binding requested: interface={InterfaceName}, localIp={LocalAddress}.");
                            }

                            client.Client.Bind(new IPEndPoint(LocalAddress, 0));

                            state = new UdpState(
                                (IPEndPoint)client.Client.LocalEndPoint,
                                client);

                            mInterfaceSockets.Add(LocalAddress, state);
                            client.BeginReceive(new AsyncCallback(DataReceived), state);
                        }
                        catch
                        {
                            client.Dispose();
                            throw;
                        }
                    }
                }

                state.u.Send(Packet, Packet.Length, EP);
                Debug.WriteLine($"UDP interface socket sent {Packet.Length} bytes: {state.e} -> {EP}");
                return true;
            }
            catch(Exception E)
            {
                Debug.WriteLine($"UDP interface socket send error ({InterfaceName}, {LocalAddress} -> {EP}): {E}");
                return false;
            }
        }

        /// <summary>
        /// Широковещательный пакет
        /// </summary>
        /// <param name="EP"></param>
        /// <param name="Packet"></param>
        public override void Send(int Port, byte[] Packet)
        {
            var socket = mUDP;

            if(socket == null)
                return;

            foreach(var endpoint in mBroadcast)
            {
                try
                {
                    socket.Send(
                        Packet,
                        Packet.Length,
                        new IPEndPoint(endpoint.Address, Port));
                }
                catch(Exception E)
                {
                    Debug.WriteLine(
                        $"UDP Socket broadcast error ({endpoint.Address}): {E}");
                }
            }
        }

        /// <summary>
        /// Адресный пакет
        /// </summary>
        /// <param name="IP"></param>
        /// <param name="Packet"></param>
        public override void Send(IPAddress IP, int Port, byte[] Packet)
        {
            try
            {
                mUDP.Send(Packet, Packet.Length, new IPEndPoint(IP, Port));
            }
            catch (Exception E)
            {
                Debug.WriteLine($"UDP Socket send error: {E}");
            }
        }

        /// <summary>
        /// Вычисляет широковещательные адреса активных IPv4-интерфейсов.
        /// Если выбран конкретный интерфейс, возвращает адрес только для него.
        /// При автоматическом выборе возвращает адреса всех активных интерфейсов.
        /// </summary>
        private static IPEndPoint[] GetBroadcastAddresses(
            IPAddress selectedAddress,
            int port)
        {
            var addresses = new HashSet<IPAddress>();

            foreach(var adapter in System.Net.NetworkInformation.NetworkInterface
                .GetAllNetworkInterfaces())
            {
                if(adapter.OperationalStatus !=
                   System.Net.NetworkInformation.OperationalStatus.Up)
                    continue;

                if(adapter.NetworkInterfaceType ==
                   System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                    continue;

                System.Net.NetworkInformation.IPInterfaceProperties properties;

                try
                {
                    properties = adapter.GetIPProperties();
                }
                catch
                {
                    continue;
                }

                foreach(var unicast in properties.UnicastAddresses)
                {
                    var address = unicast.Address;

                    if(address.AddressFamily !=
                       System.Net.Sockets.AddressFamily.InterNetwork)
                        continue;

                    if(IPAddress.IsLoopback(address))
                        continue;

                    // При выборе конкретного интерфейса остальные пропускаем.
                    if(!selectedAddress.Equals(IPAddress.Any) &&
                       !selectedAddress.Equals(address))
                        continue;

                    var mask = unicast.IPv4Mask;

                    if(mask == null)
                        continue;

                    byte[] ipBytes = address.GetAddressBytes();
                    byte[] maskBytes = mask.GetAddressBytes();

                    if(ipBytes.Length != 4 || maskBytes.Length != 4)
                        continue;

                    // Для сетей /31 и /32 широковещательная рассылка недоступна.
                    int hostBits = 0;

                    foreach(byte maskByte in maskBytes)
                    {
                        for(int bit = 0; bit < 8; bit++)
                        {
                            if((maskByte & (1 << bit)) == 0)
                                hostBits++;
                        }
                    }

                    if(hostBits < 2)
                        continue;

                    byte[] broadcastBytes = new byte[4];

                    for(int i = 0; i < 4; i++)
                    {
                        broadcastBytes[i] = (byte)(
                            ipBytes[i] | (byte)~maskBytes[i]);
                    }

                    addresses.Add(new IPAddress(broadcastBytes));
                }
            }

            // Резервный вариант, если не удалось получить маски интерфейсов.
            if(addresses.Count == 0)
                addresses.Add(IPAddress.Broadcast);

            return addresses
                .Select(address => new IPEndPoint(address, port))
                .ToArray();
        }

        /// <summary>
        /// Переподключить
        /// </summary>
        /// <param name="I"></param>
        protected override void RebindInternal(NetworkInterface I, int Port)
        {
            Unbind();
            BindClient(I.Address, Port);
        }

        /// <summary>
        /// Отключить
        /// </summary>
        /// <param name="I"></param>
        public override void Unbind()
        {
            var state = mState;
            if (state != null)
                state.StopRequest = true;

            var client = mUDP;
            mUDP = null;
            mBroadcast = Array.Empty<IPEndPoint>();
            mState = null;

            UdpState[] interfaceStates;
            lock(Locker)
            {
                interfaceStates = mInterfaceSockets.Values.ToArray();
                mInterfaceSockets.Clear();
            }

            foreach(var interfaceState in interfaceStates)
            {
                interfaceState.StopRequest = true;
                interfaceState.u?.Close();
            }

            // Close immediately: waiting for another UDP packet to release the port is unsafe.
            client?.Close();
        }

        /// <summary>
        /// Подключить приёмник
        /// </summary>
        /// <param name="A"></param>
        /// <param name="Port"></param>
        private void BindClient(IPAddress A, int Port)
        {
            IPEndPoint localEp = new IPEndPoint(A, Port);
            EndPoint remEp = new IPEndPoint(IPAddress.Any, Port);
            UdpClient U = new UdpClient();

            try
            {
                U.Client.ReceiveBufferSize = 4096 * 8;
                U.DontFragment = true;
                U.ExclusiveAddressUse = true;
                U.EnableBroadcast = true;
                U.MulticastLoopback = false;

                // На Linux принимаем пакеты на всех адресах,
                // чтобы получать широковещательные сообщения.
                U.Client.Bind(
                    OperatingSystem.IsLinux()
                        ? new IPEndPoint(IPAddress.Any, Port)
                        : localEp);

                Debug.WriteLine("Bind to " + A + ":" + Port);

                mState = new UdpState(localEp, U);

                U.BeginReceive(new AsyncCallback(DataReceived), mState);
                mUDP = U;

                // Формируем широковещательные адреса.
                mBroadcast = GetBroadcastAddresses(A, Port);

                foreach(var endpoint in mBroadcast)
                {
                    Debug.WriteLine($"UDP broadcast: {endpoint}");
                }
            }
            catch(Exception E)
            {
                U.Dispose();
                mUDP = null;
                mState = null;
                mBroadcast = Array.Empty<IPEndPoint>();

                Debug.WriteLine($"UDP Socket bind error: {E}");
            }
        }

        private void ProcessReceive(IAsyncResult R, UdpState S)
        {
            byte[] data = null;
            bool NeedReceive = true;

            // Адрес должен быть локальным для конкретного пакета,
            // а не храниться в общем S.e.
            IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);

            try
            {
                if(S.u != null)
                {
                    lock(Locker)
                    {
                        data = S.u.EndReceive(R, ref remoteEP);
                    }

                    if(S.StopRequest)
                    {
                        S.u.Close();
                        NeedReceive = false;
                    }
                    else
                    {
                        NeedReceive = false;

                        // Запускаем приём следующего пакета.
                        StartNextReceive(S);

                        // Передаём данные вместе с адресом ИМЕННО этого пакета.
                        if(data != null)
                            fireOnPacket(remoteEP, data);
                    }
                }
            }
            catch(ObjectDisposedException)
            {
                // Normal when Unbind() closes the socket while Receive is pending.
                NeedReceive = false;
            }
            catch(SocketException) when(S.StopRequest)
            {
                NeedReceive = false;
            }
            catch(Exception E)
            {
                Debug.WriteLine($"UDPSocket: {E}");
            }

            if(NeedReceive && !S.StopRequest)
                StartNextReceive(S);
        }

        private void StartNextReceive(UdpState S)
        {
            try
            {
                lock (Locker)
                {
                    if(S.StopRequest)
                        return;

                    S.u.BeginReceive(new AsyncCallback(DataReceived), S);
                }
            }
           /* catch (ObjectDisposedException E)
            {
                Debug.WriteLine("UDPSocket: " + E.Message);
            }*/
            catch (Exception E)
            {
                Debug.WriteLine("UDPSocket: " + E.Message);
            }
        }

        /// <summary>
        /// Принят пакет
        /// </summary>
        /// <param name="R"></param>
        private void DataReceived(IAsyncResult R)
        {
            UdpState S = R.AsyncState as UdpState;

            ProcessReceive(R, S);
        }
    }
}
