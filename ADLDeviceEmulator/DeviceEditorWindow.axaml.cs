using System.Net;
using System.Net.Sockets;
using Avalonia.Controls;
using ADLDeviceEmulator.Models;

namespace ADLDeviceEmulator;

public sealed partial class DeviceEditorWindow : Window
{
    public VirtualDeviceConfig Result { get; private set; } = new();

    // Конструктор без параметров нужен XAML-предпросмотру Avalonia.
    public DeviceEditorWindow()
    {
        InitializeComponent();
        WireEvents();

        if(Design.IsDesignMode)
            return;

        _transport.SelectedIndex = 0;
        _uuid.Text = Guid.NewGuid().ToString();
    }

    public DeviceEditorWindow(VirtualDeviceConfig initial, bool isNew)
    {
        InitializeComponent();
        WireEvents();

        Result = initial.Clone();
        Result.EnsurePartsInitialized();
        Title = isNew ? "Создание виртуального устройства" : "Изменение виртуального устройства";
        LoadConfig(Result);
    }

    private void WireEvents()
    {
        generateUuidButton.Click += (_, _) => _uuid.Text = Guid.NewGuid().ToString();
        saveButton.Click += async (_, _) => await SaveAndCloseAsync();
        cancelButton.Click += (_, _) => Close(false);
    }

    private void LoadConfig(VirtualDeviceConfig config)
    {
        _enabled.IsChecked = config.Enabled;
        _type.Text = config.Type;
        _name.Text = config.DeviceName;
        _uuid.Text = config.Uuid.ToString();
        _block.Value = Math.Clamp(config.Block, 0, 65535);
        _port.Value = Math.Clamp(config.Port, 1, 65535);
        _ip.Text = config.IpAddress;
        _mask.Text = config.Mask;
        _gateway.Text = config.Gateway;
        _mac.Text = config.Mac;
        _channels.Text = string.Join(",", config.GetChannelIndexes());
        _transport.SelectedIndex = Math.Clamp((int)config.Transport, 0, 1);
        _ownAddress.Text = config.OwnAddress;
        _subscriptions.Text = string.Join(Environment.NewLine, config.GetSubscriptionList());
    }

    private async Task Fail(string message, Control? control)
    {
        await Dialogs.MessageAsync(this, Title, message);
        control?.Focus();
    }

    private async Task SaveAndCloseAsync()
    {
        string type = (_type.Text ?? string.Empty).Trim().ToUpperInvariant();
        if(type.Length is < 1 or > 8)
        {
            await Fail("Тип устройства должен содержать от 1 до 8 символов.", _type);
            return;
        }
        if(string.IsNullOrWhiteSpace(_name.Text))
        {
            await Fail("Укажи название устройства.", _name);
            return;
        }
        if(!Guid.TryParse((_uuid.Text ?? string.Empty).Trim(), out Guid uuid) || uuid == Guid.Empty)
        {
            await Fail("Укажи корректный ненулевой UUID.", _uuid);
            return;
        }
        if(!IsIpv4(_ip.Text) || !IsIpv4(_mask.Text) || !IsIpv4(_gateway.Text))
        {
            await Fail("IP, маска и шлюз должны быть корректными IPv4-адресами.", null);
            return;
        }

        var channelTokens = (_channels.Text ?? string.Empty)
            .Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if(channelTokens.Any(x => !ushort.TryParse(x, out ushort n) || n == 0))
        {
            await Fail("Индексы каналов должны быть целыми числами от 1 до 65535.", _channels);
            return;
        }

        int? maxChannels = VirtualDeviceConfig.IsExecType(type) ? 24
            : VirtualDeviceConfig.IsControlType(type) ? 48
            : VirtualDeviceConfig.IsGateType(type) ? 20
            : null;
        if(maxChannels.HasValue && channelTokens.Length > maxChannels.Value)
        {
            await Fail($"Для типа {type} допускается максимум {maxChannels.Value} каналов.", _channels);
            return;
        }

        string own = (_ownAddress.Text ?? string.Empty).Trim();
        if(own.Length > 0 && !IsMulticastIpv4(own))
        {
            await Fail("Собственный адрес должен быть IPv4 multicast (224.0.0.0–239.255.255.255).", _ownAddress);
            return;
        }

        var subs = (_subscriptions.Text ?? string.Empty)
            .Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if(subs.Count > 32)
        {
            await Fail("Подписок не может быть больше 32.", _subscriptions);
            return;
        }
        if(subs.Any(x => !IsMulticastIpv4(x)))
        {
            await Fail("Все подписки должны быть IPv4 multicast-адресами.", _subscriptions);
            return;
        }

        var updated = Result.Clone();
        bool typeChanged = VirtualDeviceConfig.NormalizeType(updated.Type) != type;
        updated.Enabled = _enabled.IsChecked == true;
        updated.Type = type;
        updated.DeviceName = _name.Text!.Trim();
        updated.Uuid = uuid;
        updated.Block = (int)(_block.Value ?? 0);
        updated.Port = (int)(_port.Value ?? 21001);
        updated.IpAddress = (_ip.Text ?? string.Empty).Trim();
        updated.Mask = (_mask.Text ?? string.Empty).Trim();
        updated.Gateway = (_gateway.Text ?? string.Empty).Trim();
        updated.Mac = (_mac.Text ?? string.Empty).Trim();
        updated.Transport = (byte)Math.Max(0, _transport.SelectedIndex);
        updated.OwnAddress = own;
        updated.SetSubscriptionList(subs);

        string indexes = string.Join(",", channelTokens.Select(x => ushort.Parse(x)).Distinct());
        if(typeChanged)
        {
            // При смене типа старые дочерние объекты принадлежат другой модели устройства.
            // Создаём профиль частей заново, сохраняя общие сетевые/экранные параметры и IGMP.
            updated.ExecChannels = new List<EmulatorExecChannel>();
            updated.Streams = new List<EmulatorStream>();
            updated.ControlChannels = new List<EmulatorControlChannel>();
            updated.Groups = new List<EmulatorGroup>();
            updated.Pictures = new List<EmulatorPicture>();
            updated.Buttons = new List<EmulatorControlButton>();
            updated.PixelgateChannels = new List<EmulatorPixelgateChannel>();
            updated.GateConveyors = new List<EmulatorGateConveyor>();
            updated.ChannelIndexes = indexes;
            updated.PartsModelInitialized = false;
            updated.EnsurePartsInitialized();
        }
        else
        {
            updated.ApplyChannelIndexes(indexes);
        }

        Result = updated;
        Close(true);
    }

    private static bool IsIpv4(string? value) =>
        IPAddress.TryParse((value ?? string.Empty).Trim(), out var ip) && ip.AddressFamily == AddressFamily.InterNetwork;

    private static bool IsMulticastIpv4(string value)
    {
        if(!IsIpv4(value)) return false;
        byte first = IPAddress.Parse(value.Trim()).GetAddressBytes()[0];
        return first >= 224 && first <= 239;
    }
}
