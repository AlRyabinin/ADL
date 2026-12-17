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
        private UdpFromState mFromState = null;
        private UdpClient mUDP;
        private IPEndPoint mBroadcast;
        private object Locker = new object();

        private byte[] mBuffer = new byte[24];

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

        private class UdpFromState
        {
            public EndPoint e;
            public UdpClient u;
            public bool StopRequest = false;

            public UdpFromState(EndPoint E, UdpClient C)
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
        /// Широковещательный пакет
        /// </summary>
        /// <param name="EP"></param>
        /// <param name="Packet"></param>
        public override void Send(int Port, byte[] Packet)
        {
            try
            {
                mUDP.Send(Packet, Packet.Length, new IPEndPoint(mBroadcast.Address, Port));
            }
            catch (Exception E)
            {
                Debug.WriteLine($"UDP Socket broadcast send error: {E}");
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
            mState = null;
            mFromState = null;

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
                U.ExclusiveAddressUse = false;
                U.EnableBroadcast = true;
                U.MulticastLoopback = false;

                // Linux: сокет, привязанный к конкретному unicast-адресу, не получает broadcast-пакеты
                // (Windows получает), а устройства рассылают STATUS именно broadcast'ом.
                // Поэтому на Linux слушаем порт на всех адресах; адрес интерфейса остаётся в localEp.
                U.Client.Bind(OperatingSystem.IsLinux() ? new IPEndPoint(IPAddress.Any, Port) : localEp);

                Debug.WriteLine("Bind to " + A + ":" + Port);
                mState = new UdpState(localEp, U);
                mFromState = new UdpFromState(remEp, U);
                U.BeginReceive(new AsyncCallback(DataReceived), mState);
                mUDP = U;

                if (A.getLong() == 0)
                {
                    mBroadcast = new IPEndPoint(IPAddress.Broadcast, Port);
                }
                else
                {
                    var mBroadcastAddress = A.GetAddressBytes();
                    if (mBroadcastAddress[0] < 100)
                    {
                        mBroadcastAddress[1] = 255;
                        mBroadcastAddress[2] = 255;
                    }

                    mBroadcastAddress[3] = 255;
                    mBroadcast = new IPEndPoint(new IPAddress(mBroadcastAddress), Port);
                }
            }
            catch(Exception E)
            {
                // Dispose sockets for ports that could not be bound during the port scan.
                U.Dispose();
                mUDP = null;
                mState = null;
                mFromState = null;
                Debug.WriteLine($"UDP Socket bind error: {E}");
            }
        }

        /// <summary>
        /// Принят пакет
        /// </summary>
        /// <param name="R"></param>
        private void DataFromReceived(IAsyncResult R)
        {
            UdpFromState S = R.AsyncState as UdpFromState;

            Debug.WriteLine("DataFromReceived from ");
            try
            {
                if (S.u != null)
                {
                    S.u.Client.EndReceiveFrom(R, ref S.e);
                }
            }
            catch (ObjectDisposedException E)
            {
                Debug.WriteLine("UDPSocket: " + E.Message);
            }
            catch (Exception E)
            {
                Debug.WriteLine("UDPSocket: " + E.Message);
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
