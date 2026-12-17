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

    private readonly NumericUpDown udBlock = new() { Minimum = 1, Maximum = 999, Value = 1, FormatString = "0", Width = 120 };
    private readonly TextBlock lBaseChannel = new() { Text = "Блок 1: базовый канал 1", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock lStatus = new() { Margin = new Thickness(12, 6) };

    private readonly Button bRead = new() { Content = "Загрузить с устройства" };
    private readonly Button bDefault = new() { Content = "По умолчанию" };
    private readonly Button bOpenFile = new() { Content = "Открыть файл…" };
    private readonly Button bLoadPreset = new() { Content = "Текущий пресет" };
    private readonly Button bWrite = new() { Content = "Записать на устройство" };
    private readonly Button bSavePreset = new() { Content = "Сохранить пресет…" };
    private readonly Button bSaveFile = new() { Content = "Сохранить в файл…" };
    private readonly Button bClose = new() { Content = "Закрыть", MinWidth = 100 };

    public fExecEditor(AdlpdsService svc, Device? device, Guid dbKey, IDeviceConfigStore? store)
    {
        Svc = svc;
        Device = device;
        DbKey = dbKey;
        Store = store;
        HasDevice = device != null;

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
        static StackPanel Row(params Control[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach(var i in items) p.Children.Add(i);
            return p;
        }
        static Border Group(string title, Control content) => new()
        {
            BorderBrush = Avalonia.Media.Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(10),
            Child = new StackPanel { Spacing = 6, Children = { new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold }, content } }
        };

        var source = Group("Источник", Row(bRead, bDefault, bOpenFile, bLoadPreset));
        var write = Group("Запись", Row(bWrite, bSavePreset, bSaveFile));
        var blockRow = Row(new TextBlock { Text = "Блок:", VerticalAlignment = VerticalAlignment.Center }, udBlock, lBaseChannel);

        var tabs = new TabControl { Margin = new Thickness(12, 6) };
        tabs.Items.Add(new TabItem { Header = "Каналы", Content = _channelsHost });
        tabs.Items.Add(new TabItem { Header = "Потоки", Content = _streamsHost });

        var top = new StackPanel { Spacing = 8, Margin = new Thickness(12, 12, 12, 0) };
        top.Children.Add(source);
        top.Children.Add(write);
        top.Children.Add(blockRow);

        var bottom = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(bClose, Dock.Right);
        bClose.HorizontalContentAlignment = HorizontalAlignment.Center;
        bottom.Children.Add(bClose);
        bottom.Children.Add(lStatus);

        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(tabs);
        Content = root;

        udBlock.ValueChanged += (_, _) => UpdateBaseChannel();
        bDefault.Click += (_, _) => LoadConfig(LiveConfigDefaults.CreateExecDefault((int)(udBlock.Value ?? 1)));
        bClose.Click += (_, _) => Close();
        bRead.Click += async (_, _) => await ReadAsync();
        bWrite.Click += async (_, _) => await WriteAsync();
        bOpenFile.Click += async (_, _) => await OpenFileAsync();
        bSaveFile.Click += async (_, _) => await SaveFileAsync();
        bLoadPreset.Click += async (_, _) => await LoadPresetAsync();
        bSavePreset.Click += async (_, _) => await SavePresetAsync();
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
            .AddText("Вселенная", "Universe")
            .AddText("Патч", "Patch")
            .AddText("Преднакал", "Preheat")
            .AddText("Лимит", "Limit")
            .AddText("Кривая", "Curve")
            .AddText("Задержка, мс", "SwitchDelay");
        _channelsHost.Content = Channels;
    }

    private void SetStreams(IEnumerable<LiveStreamCfg> items)
    {
        EditableGrid<LiveStreamCfg>? grid = null;
        grid = Streams = new EditableGrid<LiveStreamCfg>(items,
            () => new LiveStreamCfg { Index = grid!.Next(x => x.Index), Protocol = "нет" });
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
        int baseCh = 1 + (block - 1) * LiveConfigDefaults.ChannelsPerBlock;
        lBaseChannel.Text = $"Блок {block}: базовый канал {baseCh}";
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

        SetChannels(cfg.Channels.OrderBy(c => c.Local).Select(CloneChannel).ToList());
        SetStreams(streams);

        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, cfg.Block));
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
        return cfg;
    }

    private void SetBusy(bool busy, string text)
    {
        lStatus.Text = text;
        bRead.IsEnabled = !busy;
        bDefault.IsEnabled = !busy;
        bOpenFile.IsEnabled = !busy;
        bWrite.IsEnabled = !busy;
        bSavePreset.IsEnabled = !busy;
        bLoadPreset.IsEnabled = !busy;
        bSaveFile.IsEnabled = !busy;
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
        bLoadPreset.IsEnabled = !string.IsNullOrEmpty(current);
        bLoadPreset.Content = current != null ? $"Текущий пресет: {current}" : "Текущий пресет";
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
