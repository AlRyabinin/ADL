using AdlpLib.LiveConfig;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AdlpLib.Models.Devices.Exec
{
    /// <summary>
    /// Полная конфигурация DIM220: исполнительные каналы, поток, параметры устройства,
    /// Art-Net и IGMP.
    /// </summary>
    public sealed class Dimmer220ConfigDto : ExecConfigDto
    {
        [JsonPropertyOrder(13)]
        public string DeviceName { get; set; } = string.Empty;

        [JsonPropertyOrder(14)]
        public int DeviceBlock { get; set; } = 1;

        [JsonPropertyOrder(15)]
        public int TargetTemperature { get; set; } = 45;

        [JsonPropertyOrder(16)]
        public bool ArtnetNet2Enabled { get; set; }

        [JsonPropertyOrder(17)]
        public bool ArtnetNet10Enabled { get; set; }

        [JsonPropertyOrder(18)]
        public string ArtnetNet2Address { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(19)]
        public string ArtnetNet2Netmask { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(20)]
        public string ArtnetNet10Address { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(21)]
        public string ArtnetNet10Netmask { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(22)]
        public int StatusTransport { get; set; }

        [JsonPropertyOrder(23)]
        public string StatusMulticastAddress { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(24)]
        public List<LiveIgmpAddressCfg> IgmpAddresses { get; set; } = new();
    }
}
