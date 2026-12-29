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
        public string CoreVersion { get; set; } = string.Empty;

        [JsonPropertyOrder(14)]
        public string DeviceName { get; set; } = string.Empty;

        [JsonPropertyOrder(15)]
        public int ConfigurationState { get; set; }

        [JsonPropertyOrder(16)]
        public int FirmwareRequestFlag { get; set; }

        [JsonPropertyOrder(17)]
        public int DeviceBlock { get; set; } = 1;

        [JsonPropertyOrder(18)]
        public int TargetTemperature { get; set; } = 45;

        [JsonPropertyOrder(19)]
        public bool ArtnetNet2Enabled { get; set; }

        [JsonPropertyOrder(20)]
        public bool ArtnetNet10Enabled { get; set; }

        [JsonPropertyOrder(21)]
        public string ArtnetNet2Address { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(22)]
        public string ArtnetNet2Netmask { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(23)]
        public string ArtnetNet10Address { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(24)]
        public string ArtnetNet10Netmask { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(25)]
        public int StatusTransport { get; set; }

        [JsonPropertyOrder(26)]
        public string StatusMulticastAddress { get; set; } = "0.0.0.0";

        [JsonPropertyOrder(27)]
        public List<LiveIgmpAddressCfg> IgmpAddresses { get; set; } = new();
    }
}
