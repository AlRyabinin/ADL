using Avalonia.Controls;
using ADLDeviceEmulator.Models;

namespace ADLDeviceEmulator;

public sealed partial class DevicePartsWindow : Window
{
    private VirtualDeviceConfig? _config;
    private VirtualDeviceConfig? _targetConfig;

    // Конструктор без параметров нужен XAML-предпросмотру Avalonia.
    public DevicePartsWindow()
    {
        InitializeComponent();
    }

    public DevicePartsWindow(VirtualDeviceConfig config)
    {
        InitializeComponent();
        _targetConfig = config ?? throw new ArgumentNullException(nameof(config));
        _config = config.Clone();
        _config.EnsurePartsInitialized();
        Title = $"Состав устройства — {_config.Display}";
        _deviceLabel.Text = $"{_config.Type} / {_config.DeviceName} / UUID {_config.Uuid}";

        _deviceParametersButton.Click += (_, _) => OpenPart(DevicePartKind.DeviceParameters);
        _execChannelsButton.Click += (_, _) => OpenPart(DevicePartKind.ExecChannels);
        _streamsButton.Click += (_, _) => OpenPart(DevicePartKind.Streams);
        _controlChannelsButton.Click += (_, _) => OpenPart(DevicePartKind.ControlChannels);
        _groupsButton.Click += (_, _) => OpenPart(DevicePartKind.Groups);
        _picturesButton.Click += (_, _) => OpenPart(DevicePartKind.Pictures);
        _buttonsButton.Click += (_, _) => OpenPart(DevicePartKind.Buttons);
        _pixelgateChannelsButton.Click += (_, _) => OpenPart(DevicePartKind.PixelgateChannels);
        _gateConveyorsButton.Click += (_, _) => OpenPart(DevicePartKind.GateConveyors);
        _igmpButton.Click += (_, _) => OpenPart(DevicePartKind.Igmp);
        _closeButton.Click += (_, _) => Apply();
        _cancelButton.Click += (_, _) => Close(false);

        ConfigureVisibleSections();
        RefreshCounts();
    }

    private void ConfigureVisibleSections()
    {
        if(_config == null) return;
        string type = VirtualDeviceConfig.NormalizeType(_config.Type);
        bool exec = VirtualDeviceConfig.IsExecType(type);
        bool control = VirtualDeviceConfig.IsControlType(type);
        bool gate = VirtualDeviceConfig.IsGateType(type);

        _execChannelsButton.IsVisible = exec;
        _streamsButton.IsVisible = exec;
        _controlChannelsButton.IsVisible = control;
        _groupsButton.IsVisible = control;
        _picturesButton.IsVisible = control;
        _buttonsButton.IsVisible = type == "PU";
        _pixelgateChannelsButton.IsVisible = gate;
        _gateConveyorsButton.IsVisible = gate;
    }

    private async void OpenPart(DevicePartKind kind)
    {
        if(_config == null) return;
        try
        {
            var editor = new DevicePartEditorWindow(_config, kind);
            if(await editor.ShowDialog<bool>(this))
            {
                _config.SyncLegacyChannelIndexes();
                RefreshCounts();
            }
        }
        catch(Exception ex)
        {
            await Dialogs.MessageAsync(this, Title, ex.Message);
        }
    }

    private void RefreshCounts()
    {
        if(_config == null) return;
        _execChannelsButton.Content = $"Каналы EXEC ({_config.ExecChannels.Count})…";
        _streamsButton.Content = $"Потоки ({_config.Streams.Count})…";
        _controlChannelsButton.Content = $"Каналы ПУ ({_config.ControlChannels.Count})…";
        _groupsButton.Content = $"Группы ({_config.Groups.Count})…";
        _picturesButton.Content = $"Картины ({_config.Pictures.Count})…";
        _buttonsButton.Content = $"Кнопки ({_config.Buttons.Count})…";
        _pixelgateChannelsButton.Content = $"Каналы PixelGate ({_config.PixelgateChannels.Count})…";
        _gateConveyorsButton.Content = $"Конвейеры Gate ({_config.GateConveyors.Count})…";
        _igmpButton.Content = $"IGMP-подписки ({_config.GetSubscriptionList().Length}/32)…";
    }

    private void Apply()
    {
        if(_config == null || _targetConfig == null)
            return;

        _config.SyncLegacyChannelIndexes();
        _targetConfig.CopyFrom(_config);
        Close(true);
    }
}
