using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace AdlpLib.Core
{
    /// <summary>
    /// База данных устройств
    /// </summary>
    class DeviceBase
    {
        /// <summary>
        /// Список устройств
        /// </summary>
        private readonly List<Device> Devices = new List<Device>();

        // UDP receive and protocol worker threads can access the device registry concurrently.
        private readonly object SyncRoot = new object();

        /// <summary>
        /// Получить устройство по адресу
        /// </summary>
        /// <param name="Endpoint"></param>
        /// <returns></returns>
        public Device GetDevice(IPEndPoint Endpoint)
        {
            lock (SyncRoot)
            {
                foreach(var D in Devices)
                {
                    if (D.CheckAddress(Endpoint))
                        return D;
                }
                return null;
            }
        }

        /// <summary>
        /// Получить устройство по UUID и номеру блока.
        /// Если UUID изменился, выполняется дополнительный поиск по адресу.
        /// </summary>
        /// <param name="endpoint">Адрес и порт отправителя.</param>
        /// <param name="uuid">UUID устройства.</param>
        /// <param name="block">Номер блока.</param>
        /// <returns>Найденное устройство или null.</returns>
        public Device GetDevice(IPEndPoint endpoint, Guid uuid, int block)
        {
            lock(SyncRoot)
            {
                if(uuid != Guid.Empty)
                {
                    // Основной поиск: UUID и номер блока.
                    var device = Devices.FirstOrDefault(
                        d => d.Uuid == uuid && d.Block == block);

                    if(device != null)
                        return device;
                }

                // Резервный поиск: адрес, порт и номер блока.
                // Позволяет обнаружить устройство после смены UUID.
                return Devices.FirstOrDefault(
                    d => d.Block == block && d.CheckAddress(endpoint));
            }
        }

        /// <summary>
        /// Получить информацию об устройстве по названию и номеру блока
        /// </summary>
        /// <param name="name">Название блока</param>
        /// <param name="block">Блок</param>
        /// <returns></returns>
        public Device GetDevice(string name, int block)
        {
            lock (SyncRoot)
            {
                foreach (var D in Devices)
                {
                    if ((D.Name == name) && (D.Block == block))
                        return D;
                }
                return null;
            }
        }

        public Device[] GetDevices() { lock (SyncRoot) return Devices.ToArray(); }

        public int OnlineDevices { get { lock (SyncRoot) return Devices.Count; } }

        /// <summary>
        /// Добавить устройство
        /// </summary>
        /// <param name="D"></param>
        public void AddDevice(Device D)
        {
            lock (SyncRoot)
                Devices.Add(D);
        }

        /// <summary>
        /// Обновить таблицу устройств
        /// </summary>
        /// <returns>true, если таблица изменилась</returns>
        public bool Update(long Time)
        {
            lock (SyncRoot)
            {
                var Temp = new List<Device>();
                foreach(var D in Devices)
                {
                    if (D.IsTimeouted(Time))
                        Temp.Add(D);
                }

                foreach (var D in Temp)
                    Devices.Remove(D);

                return Temp.Count > 0;
            }
        }
    }
}
