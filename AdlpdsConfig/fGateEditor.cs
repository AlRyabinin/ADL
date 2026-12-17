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
/// Редактор конфигурации гейта (INDIGATE — пиксельгейт).
/// Каналы отображения состояния линий управления (PARAM_OBJECT_PIXELGATE_CHANNEL).
/// Источники: устройство (живой GET_PARAM), дефолт, файл, пресет из базы.
/// </summary>
internal sealed class fGateEditor : Window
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

    private EditableGrid<LivePixelgateChannelCfg> Channels = null!;
    private readonly ContentControl _channelsHost = new();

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

    public fGateEditor(AdlpdsService svc, Device? device, Guid dbKey, IDeviceConfigStore? store)
    {
        Svc = svc;
        Device = device;
        DbKey = dbKey;
        Store = store;
        HasDevice = device != null;

        Title = HasDevice
            ? $"Редактор гейта — {Device!.Name} ({Device.Endpoint})"
            : "Редактор гейта";
        Width = 960;
        Height = 640;
        MinWidth = 780;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        BuildLayout();
        SetChannels(new List<LivePixelgateChannelCfg>());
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
        tabs.Items.Add(new TabItem { Header = "Линии управления", Content = _channelsHost });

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
        bDefault.Click += (_, _) => LoadConfig(LiveConfigDefaults.CreateGateDefault((int)(udBlock.Value ?? 1)));
        bClose.Click += (_, _) => Close();
        bRead.Click += async (_, _) => await ReadAsync();
        bWrite.Click += async (_, _) => await WriteAsync();
        bOpenFile.Click += async (_, _) => await OpenFileAsync();
        bSaveFile.Click += async (_, _) => await SaveFileAsync();
        bLoadPreset.Click += async (_, _) => await LoadPresetAsync();
        bSavePreset.Click += async (_, _) => await SavePresetAsync();
    }

    private Task Info(string text) => Dialogs.Message(this, text, Title ?? "");

    private void SetChannels(IEnumerable<LivePixelgateChannelCfg> items)
    {
        EditableGrid<LivePixelgateChannelCfg>? grid = null;
        grid = Channels = new EditableGrid<LivePixelgateChannelCfg>(items, createItem: null, allowRemove: false);
        grid.AddText("Локальный", "Local", readOnly: true).AddText("Имя", "Name").AddText("Канал", "Index");
        _channelsHost.Content = grid;
    }

    private void OnLoaded()
    {
        int block = HasDevice ? Device!.Block : 1;
        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, block));

        var preset = Store?.GetCurrentPreset(DbKey);
        if(preset?.Gate != null)
        {
            LoadConfig(preset.Gate);
            lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
        }
        else
        {
            LoadConfig(LiveConfigDefaults.CreateGateDefault(block));
        }
        UpdatePresetButton();
    }

    private void UpdateBaseChannel()
    {
        int block = (int)(udBlock.Value ?? 1);
        int baseCh = 1 + (block - 1) * LiveConfigDefaults.ChannelsPerBlock;
        lBaseChannel.Text = $"Блок {block}: базовый канал {baseCh}";
    }

    private static LivePixelgateChannelCfg CloneChannel(LivePixelgateChannelCfg c) => new()
    {
        Local = c.Local, Name = c.Name, Index = c.Index
    };

    private void LoadConfig(LiveGateConfig cfg)
    {
        SetChannels(cfg.Channels.OrderBy(c => c.Local).Select(CloneChannel).ToList());

        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, cfg.Block));

        UpdateBaseChannel();
        lStatus.Text = $"Загружено: {Channels.Items.Count} каналов отображения";
    }

    private LiveGateConfig BuildConfig()
    {
        Channels.Commit();

        return new LiveGateConfig
        {
            Block = (int)(udBlock.Value ?? 1),
            Channels = Channels.Items.Select(CloneChannel).ToList()
        };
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

        SetBusy(true, $"Чтение с устройства {Device.Endpoint}…");
        bool sent = Svc.ReadGateConfig(Device, (dev, cfg, ok) =>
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
        bool sent = Svc.WriteGateConfig(Device, cfg, (dev, ok) =>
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
        var file = await FileDialogs.OpenFile(this, "Открыть конфигурацию гейта",
            FileDialogs.Json, FileDialogs.All);
        if(file == null)
            return;

        try
        {
            var cfg = JsonSerializer.Deserialize<LiveGateConfig>(await FileDialogs.ReadAllText(file));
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
        var file = await FileDialogs.SaveFile(this, "Сохранить конфигурацию гейта", "gate-config.json", "json", FileDialogs.Json);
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
        if(preset?.Gate == null)
        {
            await Info("Нет текущего пресета для этого устройства.");
            return;
        }
        LoadConfig(preset.Gate);
        lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
    }

    private async Task SavePresetAsync()
    {
        if(Store == null)
            return;

        string? name = await Dialogs.Prompt(this, "Имя пресета",
            Store.GetCurrentPreset(DbKey)?.PresetName ?? $"Конфигурация {Device?.Name ?? "гейт"} блок {(int)(udBlock.Value ?? 1)}");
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
            DeviceType = LiveDeviceTypes.Gate,
            DeviceName = Device?.Name ?? "INDIGATE",
            PresetName = name,
            Block = (int)(udBlock.Value ?? 1),
            IsCurrent = true,
            Gate = BuildConfig()
        };
        Store.AddOrUpdatePreset(preset);
        Store.SetCurrent(DbKey, preset.Id);
        Store.Save();

        UpdatePresetButton();
        lStatus.Text = "Пресет «" + name + "» сохранён в базе " + Store.Location;
    }
}
