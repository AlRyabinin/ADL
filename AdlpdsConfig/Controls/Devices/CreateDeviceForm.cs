using Avalonia.Controls;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>Создание нового устройства: тип, число каналов (и конвейеров для NetGate).</summary>
public sealed class CreateDeviceForm : DialogWindow
{
    private readonly ComboBox TypeComboBox = new() { MinWidth = 160 };
    private readonly ComboBox ChannelCountComboBox = new() { MinWidth = 160 };
    private readonly ComboBox ConveyorCountComboBox = new() { MinWidth = 160 };
    private readonly TextBlock label3;

    public DeviceConfigDtoBase? CreatedDevice { get; private set; }

    public string SelectedType { get; set; } = "";

    public CreateDeviceForm() : base("Создание устройства", 380)
    {
        OkButton.Content = "Сохранить";

        TypeComboBox.ItemsSource = new[] { "IKB", "DIM220", "Dimmer cabinet", "NetGate", "PU 6", "PU BW", "PU color" };
        AddRow("Тип:", TypeComboBox);
        AddRow("Количество каналов:", ChannelCountComboBox);
        label3 = AddRow("Количество конвейеров:", ConveyorCountComboBox);
        label3.IsVisible = false;
        ConveyorCountComboBox.IsVisible = false;

        TypeComboBox.SelectionChanged += (_, _) => TypeChanged();
        TypeComboBox.SelectedIndex = 0;
    }

    private void TypeChanged()
    {
        if(TypeComboBox.SelectedItem == null)
            return;

        label3.IsVisible = false;
        ConveyorCountComboBox.IsVisible = false;
        ConveyorCountComboBox.ItemsSource = null;

        SelectedType = TypeComboBox.SelectedItem.ToString()!;

        string[] channels;
        switch(SelectedType)
        {
            case "IKB": channels = new[] { "24" }; break;
            case "DIM220": channels = new[] { "6", "12", "24" }; break;
            case "Dimmer cabinet": channels = new[] { "48", "96" }; break;
            case "NetGate":
                channels = new[] { "12", "24", "48" };
                label3.IsVisible = true;
                ConveyorCountComboBox.IsVisible = true;
                ConveyorCountComboBox.ItemsSource = new[] { "4", "8" };
                ConveyorCountComboBox.SelectedIndex = 0;
                break;
            case "PU 6": channels = new[] { "6" }; break;
            case "PU BW": channels = new[] { "6", "12", "24" }; break;
            case "PU color": channels = new[] { "12", "24", "48", "96" }; break;
            default: channels = new[] { "Нет данных" }; break;
        }

        ChannelCountComboBox.ItemsSource = channels;
        ChannelCountComboBox.SelectedIndex = 0;
    }

    protected override async Task<bool> ValidateAsync()
    {
        if(TypeComboBox.SelectedItem == null)
        {
            await Warn("Пожалуйста, выберите тип устройства.", "Внимание");
            return false;
        }

        SelectedType = TypeComboBox.SelectedItem.ToString()!;

        if(ChannelCountComboBox.SelectedItem == null)
        {
            await Warn("Пожалуйста, выберите количество каналов.", "Внимание");
            return false;
        }

        if(!int.TryParse(ChannelCountComboBox.SelectedItem.ToString(), out int channelCount))
        {
            await Warn("Некорректное количество каналов.");
            return false;
        }

        int conveyorCount = 0;
        if(ConveyorCountComboBox.IsVisible)
        {
            if(ConveyorCountComboBox.SelectedItem == null)
            {
                await Warn("Пожалуйста, выберите количество конвейеров.", "Внимание");
                return false;
            }

            if(!int.TryParse(ConveyorCountComboBox.SelectedItem.ToString(), out int cbConveyorCount))
            {
                await Warn("Некорректное количество конвейеров.");
                return false;
            }

            conveyorCount = cbConveyorCount;
        }

        switch(SelectedType)
        {
            case "IKB":
            case "DIM220":
            case "Dimmer cabinet":
            {
                ExecConfigDto exec = SelectedType switch
                {
                    "IKB" => new IkbConfigDto(),
                    "DIM220" => new Dimmer220ConfigDto(),
                    "Dimmer cabinet" => new DimmerCabinetConfigDto(),
                    _ => throw new InvalidOperationException($"Неизвестный тип устройства: {SelectedType}")
                };

                exec.Channels = new List<LiveChannelCfg>(channelCount);
                exec.Streams = new List<LiveStreamCfg>();

                for(int i = 1; i <= channelCount; i++)
                {
                    exec.Channels.Add(new LiveChannelCfg
                    {
                        Local = i,
                        GlobalIndex = i,
                        Name = $"Канал {i}",
                        Control = "adlp",
                        Wide = false,
                        StreamId = 0,
                        Patch = 0,
                        Preheat = 0,
                        Limit = 100,
                        Curve = 0,
                        SwitchDelay = 0
                    });
                }

                CreatedDevice = exec;
                break;
            }
            case "NetGate":
            {
                var netGate = new NetGateConfigDto
                {
                    ConveyorCount = conveyorCount,
                    Conveyors = new List<NetGateConveyorCfg>(conveyorCount),
                    Channels = new List<NetGateChannelCfg>(channelCount),
                    Pictures = new List<NetGatePictureCfg>()
                };

                for(int i = 1; i <= conveyorCount; i++)
                {
                    netGate.Conveyors.Add(new NetGateConveyorCfg
                    {
                        Local = i,
                        SourceA = new NetGateSourceCfg { Protocol = "sACN", Universe = i },
                        SourceB = new NetGateSourceCfg { Protocol = "artnet", Universe = i - 1 },
                        SourceC = new NetGateSourceCfg { Protocol = "artnet", Universe = i - 1 },
                        Destination = new NetGateSourceCfg { Protocol = "dmx", Universe = i - 1 },
                        SourceSelect = 0,
                        SumType = 0,
                        Frequency = 0,
                        Recordable = false,
                        Timeouted = false,
                        RdmEnabled = false,
                        SumBFrom = 0,
                        SumBTo = 255,
                        SumCFrom = 256,
                        SumCTo = 511
                    });
                }

                for(int i = 1; i <= channelCount; i++)
                {
                    netGate.Channels.Add(new NetGateChannelCfg
                    {
                        Local = i,
                        Name = $"Канал {i}",
                        Index = i
                    });
                }

                CreatedDevice = netGate;
                break;
            }

            case "PU 6":
                CreatedDevice = FillPu(new Pu6ConfigDto(), channelCount);
                break;

            case "PU BW":
                CreatedDevice = FillPu(new PuBWConfigDto(), channelCount);
                break;

            case "PU color":
                CreatedDevice = FillPu(new PuColorConfigDto(), channelCount);
                break;

            default:
                await Warn("Неизвестный тип устройства.");
                return false;
        }

        return true;
    }

    private static T FillPu<T>(T pu, int channelCount) where T : PuConfigDtoBase
    {
        pu.Groups = [];
        pu.Channels = new List<LiveControlChannelCfg>(channelCount);
        pu.Pictures = [];
        pu.Buttons = [];

        for(int i = 1; i <= channelCount; i++)
        {
            pu.Channels.Add(new LiveControlChannelCfg
            {
                Local = i,
                Name = $"Канал {i}",
                Index = i,
                Type = 1
            });
        }
        return pu;
    }
}
