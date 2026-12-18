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
        tabs.Items.Add(new TabItem
        {
            Header = "Линии управления",
            Content = _channelsHost
        });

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

        miDefault.Click += (_, _) =>
            LoadConfig(LiveConfigDefaults.CreateGateDefault((int)(udBlock.Value ?? 1)));

        miRead.Click += async (_, _) => await ReadAsync();
        miWrite.Click += async (_, _) => await WriteAsync();
        miOpenFile.Click += async (_, _) => await OpenFileAsync();
        miSaveFile.Click += async (_, _) => await SaveFileAsync();
        miLoadPreset.Click += async (_, _) => await LoadPresetAsync();
        miSavePreset.Click += async (_, _) => await SavePresetAsync();

        bClose.Click += (_, _) => Close();

        miRead.IsEnabled = HasDevice;
        miWrite.IsEnabled = HasDevice;
        miLoadPreset.IsEnabled = Store?.GetCurrentPreset(DbKey)?.Gate != null;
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

        miRead.IsEnabled = !busy && HasDevice;
        miDefault.IsEnabled = !busy;
        miOpenFile.IsEnabled = !busy;
        miWrite.IsEnabled = !busy && HasDevice;
        miSavePreset.IsEnabled = !busy;
        miLoadPreset.IsEnabled = !busy && Store?.GetCurrentPreset(DbKey)?.Gate != null;
        miSaveFile.IsEnabled = !busy;
    }

    private void UpdatePresetButton()
    {
        string? current = Store?.GetCurrentPreset(DbKey)?.PresetName;

        miLoadPreset.IsEnabled = !string.IsNullOrEmpty(current);
        miLoadPreset.Header = current != null
            ? $"Загрузить текущий пресет: {current}"
            : "Загрузить текущий пресет";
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
