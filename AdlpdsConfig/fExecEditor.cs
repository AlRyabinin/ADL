using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using AdlpdsConfig.Controls;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Core;
using AdlpLib.LiveConfig;

namespace AdlpdsConfig;

/// <summary>
/// Редактор конфигурации исполнительного устройства (IKB).
/// Источники: устройство (живой GET_PARAM), дефолт, файл, пресет из базы.
/// </summary>
internal sealed class fExecEditor : Window
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic)
    };

    private readonly AdlpdsService Svc;
    private readonly Device? Device;
    private readonly Guid DbKey;
    private readonly IDeviceConfigStore? Store;
    private readonly bool HasDevice;
    private bool _closed;

    private EditableGrid<LiveChannelCfg> Channels = null!;
    private EditableGrid<LiveStreamCfg> Streams = null!;
    private readonly ContentControl _channelsHost = new();
    private readonly ContentControl _streamsHost = new();
    private readonly bool IsDimmer220;

    private readonly TextBox tbDimmerName = new() { Width = 240 };
    private readonly NumericUpDown udDimmerDeviceBlock = new() { Minimum = 0, Maximum = 65535, Value = 1, FormatString = "0", Width = 140 };
    private readonly NumericUpDown udDimmerStartChannel = new() { Minimum = 1, Maximum = 512, Value = 1, FormatString = "0", Width = 140 };
    private readonly NumericUpDown udDimmerTargetTemperature = new() { Minimum = 0, Maximum = 60, Value = 45, FormatString = "0", Width = 140 };
    private readonly CheckBox chkArtnetNet2Enabled = new() { Content = "Включить Art-Net 2.x" };
    private readonly CheckBox chkArtnetNet10Enabled = new() { Content = "Включить Art-Net 10.x" };
    private readonly TextBox tbArtnetNet2Address = new() { Width = 200 };
    private readonly TextBox tbArtnetNet2Netmask = new() { Width = 200 };
    private readonly TextBox tbArtnetNet10Address = new() { Width = 200 };
    private readonly TextBox tbArtnetNet10Netmask = new() { Width = 200 };
    private readonly NumericUpDown udDimmerStatusTransport = new() { Minimum = 0, Maximum = 1, Value = 0, FormatString = "0", Width = 140 };
    private readonly TextBox tbDimmerStatusMulticast = new() { Width = 200 };
    private string DimmerCoreVersion = string.Empty;
    private readonly TextBlock lDimmerCoreVersion = new() { VerticalAlignment = VerticalAlignment.Center };
    private List<LiveIgmpAddressCfg> IgmpAddresses = new();
    private EditableGrid<LiveIgmpAddressCfg>? _gridIgmp;

    private readonly NumericUpDown udBlock = new() { Minimum = 1, Maximum = 999, Value = 1, FormatString = "0", Width = 120 };
    private readonly TextBlock lBaseChannel = new() { Text = "Блок 1: базовый канал 1", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock lStatus = new() { Margin = new Thickness(12, 6) };

    private readonly MenuItem miRead = new() { Header = "Загрузить с устройства" };
    private readonly MenuItem miDefault = new() { Header = "По умолчанию" };
    private readonly MenuItem miOpenFile = new() { Header = "Открыть файл…" };
    private readonly MenuItem miLoadPreset = new() { Header = "Загрузить текущий пресет" };
    private readonly MenuItem miWrite = new() { Header = "Записать на устройство" };
    private readonly MenuItem miSavePreset = new() { Header = "Сохранить пресет…" };
    private readonly MenuItem miSaveFile = new() { Header = "Сохранить в файл…" };
    private readonly Button bClose = new()
    {
        Content = "Закрыть",
        MinWidth = 100,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center
    };

    public fExecEditor(AdlpdsService svc, Device? device, Guid dbKey, IDeviceConfigStore? store)
    {
        Svc = svc;
        Device = device;
        DbKey = dbKey;
        Store = store;
        HasDevice = device != null;
        IsDimmer220 = LiveDeviceTypes.IsDim220(device?.Name ?? string.Empty);

        Title = HasDevice
            ? $"Редактор исполнительного устройства — {Device!.Name} ({Device.Endpoint})"
            : "Редактор исполнительного устройства";
        Width = 960;
        Height = 640;
        MinWidth = 780;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        BuildLayout();
        SetChannels(new List<LiveChannelCfg>());
        SetStreams(new List<LiveStreamCfg>());
        UpdateBaseChannel();

        Opened += (_, _) => OnLoaded();
        Closed += (_, _) => _closed = true;
    }

    private void BuildLayout()
    {
        var menu = new Menu
        {
            Items =
        {
            new MenuItem
            {
                Header = "Файл",
                Items = { miOpenFile, miSaveFile }
            },
            new MenuItem
            {
                Header = "Конфигурация",
                Items = { miDefault, miLoadPreset, miSavePreset }
            },
            new MenuItem
            {
                Header = "Устройство",
                Items = { miRead, miWrite }
            }
        }
        };

        var blockRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12, 8)
        };

        blockRow.Children.Add(new TextBlock
        {
            Text = "Блок:",
            VerticalAlignment = VerticalAlignment.Center
        });
        blockRow.Children.Add(udBlock);
        blockRow.Children.Add(lBaseChannel);

        var tabs = new TabControl { Margin = new Thickness(12, 6) };
        tabs.Items.Add(new TabItem { Header = "Каналы", Content = _channelsHost });
        tabs.Items.Add(new TabItem { Header = "Потоки", Content = _streamsHost });
        if(IsDimmer220)
        {
            tabs.Items.Add(new TabItem { Header = "DIM220", Content = BuildDimmerParametersTab() });
            tabs.Items.Add(new TabItem { Header = "IGMP", Content = BuildIgmpTab() });
        }

        var bottom = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(bClose, Dock.Right);
        bottom.Children.Add(bClose);
        bottom.Children.Add(lStatus);

        var root = new DockPanel();

        DockPanel.SetDock(menu, Dock.Top);
        DockPanel.SetDock(blockRow, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);

        root.Children.Add(menu);
        root.Children.Add(blockRow);
        root.Children.Add(bottom);
        root.Children.Add(tabs);

        Content = root;

        udBlock.ValueChanged += (_, _) => UpdateBaseChannel();
        udDimmerStartChannel.ValueChanged += (_, _) => UpdateBaseChannel();

        miDefault.Click += (_, _) =>
            LoadConfig(LiveConfigDefaults.CreateExecDefault((int)(udBlock.Value ?? 1)));

        miRead.Click += async (_, _) => await ReadAsync();
        miWrite.Click += async (_, _) => await WriteAsync();
        miOpenFile.Click += async (_, _) => await OpenFileAsync();
        miSaveFile.Click += async (_, _) => await SaveFileAsync();
        miLoadPreset.Click += async (_, _) => await LoadPresetAsync();
        miSavePreset.Click += async (_, _) => await SavePresetAsync();

        bClose.Click += (_, _) => Close();

        miRead.IsEnabled = HasDevice;
        miWrite.IsEnabled = HasDevice;
        miLoadPreset.IsEnabled = Store?.GetCurrentPreset(DbKey)?.Exec != null;
    }

    private Task Info(string text) => Dialogs.Message(this, text, Title ?? "");

    private void SetChannels(IEnumerable<LiveChannelCfg> items)
    {
        Channels = new EditableGrid<LiveChannelCfg>(items, createItem: null, allowRemove: false);
        Channels.AddText("№", "Local", readOnly: true)
            .AddText("Глобальный №", "GlobalIndex")
            .AddText("Имя", "Name")
            .AddText("Управление", "Control")
            .AddCheck("16 бит", "Wide")
            .AddText("Протокол", "Protocol")
            .AddText("Universe", "Universe")
            .AddText("SubNet", "Patch")
            .AddText("Преднакал", "Preheat")
            .AddText("Лимит", "Limit")
            .AddText("Кривая", "Curve")
            .AddText("Задержка, мс", "SwitchDelay");
        _channelsHost.Content = Channels;
    }

    private void SetStreams(IEnumerable<LiveStreamCfg> items)
    {
        EditableGrid<LiveStreamCfg>? grid = null;
        grid = Streams = new EditableGrid<LiveStreamCfg>(
            items,
            IsDimmer220 ? null : () => new LiveStreamCfg { Index = grid!.Next(x => x.Index), Protocol = "нет" },
            allowRemove: !IsDimmer220);
        grid.AddText("№", "Index").AddText("Протокол", "Protocol").AddText("Вселенная", "Universe").AddText("Адрес", "Address");
        _streamsHost.Content = grid;
    }

    private void OnLoaded()
    {
        int block = HasDevice ? Device!.Block : 1;
        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, block));

        var preset = Store?.GetCurrentPreset(DbKey);
        if(preset?.Exec != null)
        {
            LoadConfig(preset.Exec);
            lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
        }
        else
        {
            LoadConfig(LiveConfigDefaults.CreateExecDefault(HasDevice ? Device!.Block : 1));
        }
        UpdatePresetButton();
    }

    private void UpdateBaseChannel()
    {
        int block = (int)(udBlock.Value ?? 1);
        int baseCh = IsDimmer220
            ? Math.Max(1, (int)(udDimmerStartChannel.Value ?? 1))
            : 1 + (block - 1) * LiveConfigDefaults.ChannelsPerBlock;
        lBaseChannel.Text = IsDimmer220
            ? $"Базовый канал: {baseCh}"
            : $"Блок {block}: базовый канал {baseCh}";

        if(IsDimmer220 && Channels != null)
        {
            foreach(var channel in Channels.Items)
                channel.GlobalIndex = baseCh + channel.Local - 1;
        }
    }

    private static LiveChannelCfg CloneChannel(LiveChannelCfg c) => new()
    {
        Local = c.Local, GlobalIndex = c.GlobalIndex, Name = c.Name, Control = c.Control, Wide = c.Wide,
        StreamId = c.StreamId, Patch = c.Patch, Preheat = c.Preheat, Limit = c.Limit, Curve = c.Curve,
        SwitchDelay = c.SwitchDelay
    };

    private static LiveStreamCfg CloneStream(LiveStreamCfg s) => new()
    {
        Index = s.Index, Protocol = s.Protocol, Universe = s.Universe, Address = s.Address
    };

    private void LoadConfig(LiveExecConfig cfg)
    {
        var streams = cfg.Streams.OrderBy(s => s.Index).Select(CloneStream).ToList();
        foreach(var s in streams)
        {
            var name = LiveConfigDefaults.ProtocolName(LiveConfigDefaults.StreamTypeFor(s.Protocol));
            if(name == "device")
                name = "нет";
            s.Protocol = name;
        }

        int baseChannel = IsDimmer220 && cfg.StartChannel > 0
            ? cfg.StartChannel
            : 1 + (cfg.Block - 1) * LiveConfigDefaults.ChannelsPerBlock;
        SetChannels(cfg.Channels.OrderBy(c => c.Local).Select(c =>
        {
            var clone = CloneChannel(c);
            if(IsDimmer220)
                clone.GlobalIndex = baseChannel + clone.Local - 1;
            return clone;
        }).ToList());
        SetStreams(streams);

        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, cfg.Block));
        if(IsDimmer220)
        {
            DimmerCoreVersion = cfg.CoreVersion ?? string.Empty;
            tbDimmerName.Text = cfg.DeviceName ?? string.Empty;
            Clamp(udDimmerDeviceBlock, cfg.DeviceBlock);
            Clamp(udDimmerStartChannel, cfg.StartChannel > 0 ? cfg.StartChannel : cfg.GetBaseChannel());
            Clamp(udDimmerTargetTemperature, cfg.TargetTemperature);
            chkArtnetNet2Enabled.IsChecked = cfg.ArtnetNet2Enabled;
            chkArtnetNet10Enabled.IsChecked = cfg.ArtnetNet10Enabled;
            tbArtnetNet2Address.Text = cfg.ArtnetNet2Address ?? "0.0.0.0";
            tbArtnetNet2Netmask.Text = cfg.ArtnetNet2Netmask ?? "0.0.0.0";
            tbArtnetNet10Address.Text = cfg.ArtnetNet10Address ?? "0.0.0.0";
            tbArtnetNet10Netmask.Text = cfg.ArtnetNet10Netmask ?? "0.0.0.0";
            Clamp(udDimmerStatusTransport, cfg.StatusTransport);
            tbDimmerStatusMulticast.Text = cfg.StatusMulticastAddress ?? "0.0.0.0";
            IgmpAddresses = cfg.IgmpAddresses?.OrderBy(x => x.Index).ToList() ?? new();
            if(_gridIgmp != null)
            {
                _gridIgmp.Items.Clear();
                foreach(var address in IgmpAddresses)
                    _gridIgmp.Items.Add(address);
            }
            lDimmerCoreVersion.Text = DimmerCoreVersion;
        }
        UpdateBaseChannel();
        lStatus.Text = $"Загружено: {Channels.Items.Count} каналов, {Streams.Items.Count} потоков";
    }

    private LiveExecConfig BuildConfig()
    {
        Channels.Commit();
        Streams.Commit();

        var cfg = new LiveExecConfig { Block = (int)(udBlock.Value ?? 1) };
        cfg.Channels.AddRange(Channels.Items.Select(CloneChannel));
        cfg.Streams.AddRange(Streams.Items.Select(CloneStream));

        if(IsDimmer220)
        {
            cfg.StartChannel = (int)(udDimmerStartChannel.Value ?? 1);
            cfg.DeviceName = tbDimmerName.Text ?? string.Empty;
            cfg.DeviceBlock = (int)(udDimmerDeviceBlock.Value ?? 1);
            cfg.TargetTemperature = (int)(udDimmerTargetTemperature.Value ?? 45);
            cfg.ArtnetNet2Enabled = chkArtnetNet2Enabled.IsChecked ?? false;
            cfg.ArtnetNet10Enabled = chkArtnetNet10Enabled.IsChecked ?? false;
            cfg.ArtnetNet2Address = tbArtnetNet2Address.Text ?? "0.0.0.0";
            cfg.ArtnetNet2Netmask = tbArtnetNet2Netmask.Text ?? "0.0.0.0";
            cfg.ArtnetNet10Address = tbArtnetNet10Address.Text ?? "0.0.0.0";
            cfg.ArtnetNet10Netmask = tbArtnetNet10Netmask.Text ?? "0.0.0.0";
            cfg.StatusTransport = (int)(udDimmerStatusTransport.Value ?? 0);
            cfg.StatusMulticastAddress = tbDimmerStatusMulticast.Text ?? "0.0.0.0";
            cfg.IgmpAddresses = _gridIgmp?.Items.ToList() ?? IgmpAddresses.ToList();
        }
        return cfg;
    }

    private static void Clamp(NumericUpDown control, int value) =>
        control.Value = Math.Max(control.Minimum, Math.Min(control.Maximum, value));

    private Control BuildDimmerParametersTab()
    {
        var table = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("270,*"),
            RowSpacing = 8,
            Margin = new Thickness(12)
        };

        void AddRow(string label, Control control)
        {
            int row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(caption, row);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            table.Children.Add(caption);
            table.Children.Add(control);
        }

        AddRow("Версия ADLPDS:", lDimmerCoreVersion);
        AddRow("Имя устройства:", tbDimmerName);
        AddRow("Номер блока (DeviceBlock):", udDimmerDeviceBlock);
        AddRow("Базовый канал (DeviceStartChannel):", udDimmerStartChannel);
        AddRow("Целевая температура, °C:", udDimmerTargetTemperature);
        AddRow("Art-Net 2.x:", chkArtnetNet2Enabled);
        AddRow("Art-Net 2.x — IP:", tbArtnetNet2Address);
        AddRow("Art-Net 2.x — маска:", tbArtnetNet2Netmask);
        AddRow("Art-Net 10.x:", chkArtnetNet10Enabled);
        AddRow("Art-Net 10.x — IP:", tbArtnetNet10Address);
        AddRow("Art-Net 10.x — маска:", tbArtnetNet10Netmask);
        AddRow("0 — Broadcast, 1 — Multicast:", udDimmerStatusTransport);
        AddRow("Multicast-адрес статусов:", tbDimmerStatusMulticast);

        return new ScrollViewer { Content = table };
    }

    private Control BuildIgmpTab()
    {
        var grid = _gridIgmp = new EditableGrid<LiveIgmpAddressCfg>(
            IgmpAddresses,
            createItem: null,
            allowRemove: false);
        grid.AddText("№", "Index", readOnly: true)
            .AddText("Multicast-адрес", "Address");
        return grid;
    }

    private void SetBusy(bool busy, string text)
    {
        lStatus.Text = text;

        miRead.IsEnabled = !busy && HasDevice;
        miDefault.IsEnabled = !busy;
        miOpenFile.IsEnabled = !busy;
        miWrite.IsEnabled = !busy && HasDevice;
        miSavePreset.IsEnabled = !busy;
        miLoadPreset.IsEnabled = !busy && Store?.GetCurrentPreset(DbKey)?.Exec != null;
        miSaveFile.IsEnabled = !busy;
    }

    private async Task ReadAsync()
    {
        if(!HasDevice)
        {
            await Info("Нет устройства.");
            return;
        }

        int count = Device!.Channels > 0 ? Device.Channels : LiveConfigDefaults.ChannelsPerBlock;
        SetBusy(true, $"Чтение с устройства {Device.Endpoint}…");
        bool sent = Svc.ReadExecConfig(Device, count, 2, (dev, cfg, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(_closed)
                    return;
                SetBusy(false, ok
                    ? "Конфигурация прочитана с устройства"
                    : "Не удалось прочитать конфигурацию с устройства (таймаут).");
                if(ok)
                    LoadConfig(cfg);
            }));
        if(!sent)
        {
            SetBusy(false, "Не удалось отправить запрос.");
            await Info("Не удалось отправить запрос.");
        }
    }

    private async Task WriteAsync()
    {
        if(!HasDevice)
        {
            await Info("Нет устройства.");
            return;
        }

        var cfg = BuildConfig();
        SetBusy(true, $"Запись на устройство {Device!.Endpoint}…");
        bool sent = Svc.WriteExecConfig(Device, cfg, (dev, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(_closed)
                    return;
                SetBusy(false, ok
                    ? "Конфигурация записана на устройство"
                    : "Не удалось записать конфигурацию (таймаут).");
            }));
        if(!sent)
        {
            SetBusy(false, "Не удалось отправить запрос.");
            await Info("Не удалось отправить запрос.");
        }
    }

    private async Task OpenFileAsync()
    {
        var file = await FileDialogs.OpenFile(this, "Открыть конфигурацию",
            FileDialogs.Json, FileDialogs.All);
        if(file == null)
            return;

        try
        {
            var cfg = JsonSerializer.Deserialize<LiveExecConfig>(await FileDialogs.ReadAllText(file));
            if(cfg == null)
                throw new Exception("Пустой файл.");
            LoadConfig(cfg);
            lStatus.Text = "Загружено из файла " + file.Name;
        }
        catch(Exception ex)
        {
            await Info("Не удалось открыть файл:\n" + ex.Message);
        }
    }

    private async Task SaveFileAsync()
    {
        var file = await FileDialogs.SaveFile(this, "Сохранить конфигурацию", "exec-config.json", "json", FileDialogs.Json);
        if(file == null)
            return;

        try
        {
            await FileDialogs.WriteAllText(file, JsonSerializer.Serialize(BuildConfig(), JsonOpts));
            lStatus.Text = "Сохранено в файл " + file.Name;
        }
        catch(Exception ex)
        {
            await Info("Не удалось сохранить файл:\n" + ex.Message);
        }
    }

    private void UpdatePresetButton()
    {
        string? current = Store?.GetCurrentPreset(DbKey)?.PresetName;

        miLoadPreset.IsEnabled = !string.IsNullOrEmpty(current);
        miLoadPreset.Header = current != null
            ? $"Загрузить текущий пресет: {current}"
            : "Загрузить текущий пресет";
    }

    private async Task LoadPresetAsync()
    {
        var preset = Store?.GetCurrentPreset(DbKey);
        if(preset?.Exec == null)
        {
            await Info("Нет текущего пресета для этого устройства.");
            return;
        }
        LoadConfig(preset.Exec);
        lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
    }

    private async Task SavePresetAsync()
    {
        if(Store == null)
            return;

        string? name = await Dialogs.Prompt(this, "Имя пресета",
            Store.GetCurrentPreset(DbKey)?.PresetName ?? $"Конфигурация {Device?.Name} блок {(int)(udBlock.Value ?? 1)}");
        if(name == null)
            return;
        name = name.Trim();
        if(name.Length == 0)
            return;

        var existing = Store.GetCurrentPreset(DbKey)
                       ?? Store.GetPresets(DbKey).FirstOrDefault(p => p.PresetName == name);

        var preset = new DeviceConfigPreset
        {
            Id = existing?.Id ?? Guid.NewGuid(),
            DeviceUuid = DbKey,
            DeviceType = LiveDeviceTypes.Exec,
            DeviceName = Device?.Name ?? "IKB",
            PresetName = name,
            Block = (int)(udBlock.Value ?? 1),
            IsCurrent = true,
            Exec = BuildConfig()
        };
        Store.AddOrUpdatePreset(preset);
        Store.SetCurrent(DbKey, preset.Id);
        Store.Save();

        UpdatePresetButton();
        lStatus.Text = "Пресет «" + name + "» сохранён в базе " + Store.Location;
    }
}
