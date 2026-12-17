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
/// Редактор конфигурации управляющего устройства (ПУ).
/// Каналы, группы, картины; у цветного ПУ — дополнительно кнопки и настройки экрана.
/// Источники: устройство (живой GET_PARAM), дефолт, файл, пресет из базы.
/// </summary>
internal sealed class fPuEditor : Window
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
    private readonly bool IsColor;
    private bool _closed;

    private EditableGrid<LiveControlChannelCfg> Channels = null!;
    private EditableGrid<LiveControlGroupCfg> Groups = null!;
    private EditableGrid<LiveControlPictureCfg> Pictures = null!;
    private EditableGrid<LiveControlButtonCfg> Buttons = null!;
    private readonly ContentControl _hostChannels = new(), _hostGroups = new(), _hostPictures = new(), _hostButtons = new();

    private readonly NumericUpDown udBlock = new() { Minimum = 1, Maximum = 999, Value = 1, FormatString = "0", Width = 120 };
    private readonly TextBlock lBaseChannel = new() { Text = "Блок 1: базовый канал 1", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock lStatus = new() { Margin = new Thickness(12, 6) };

    private NumericUpDown udPriority = null!, udPicSwitch = null!, udPageCount = null!, udSwapX = null!,
        udSwapY = null!, udBrightness = null!, udBrightnessSleep = null!, udSleepTimeout = null!;

    private readonly Button bRead = new() { Content = "Загрузить с устройства" };
    private readonly Button bDefault = new() { Content = "По умолчанию" };
    private readonly Button bOpenFile = new() { Content = "Открыть файл…" };
    private readonly Button bLoadPreset = new() { Content = "Текущий пресет" };
    private readonly Button bWrite = new() { Content = "Записать на устройство" };
    private readonly Button bSavePreset = new() { Content = "Сохранить пресет…" };
    private readonly Button bSaveFile = new() { Content = "Сохранить в файл…" };
    private readonly Button bClose = new() { Content = "Закрыть", MinWidth = 100 };

    public fPuEditor(AdlpdsService svc, Device? device, Guid dbKey, IDeviceConfigStore? store)
    {
        Svc = svc;
        Device = device;
        DbKey = dbKey;
        Store = store;
        HasDevice = device != null;
        IsColor = LiveDeviceTypes.IsColorPanel(device?.Name ?? "");

        Title = HasDevice
            ? $"Редактор управляющего устройства — {Device!.Name} ({Device.Endpoint})"
            : "Редактор управляющего устройства";
        Width = 960;
        Height = 680;
        MinWidth = 780;
        MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        BuildLayout();
        SetGrids(new(), new(), new(), new());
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

        var top = new StackPanel { Spacing = 8, Margin = new Thickness(12, 12, 12, 0) };
        top.Children.Add(Group("Источник", Row(bRead, bDefault, bOpenFile, bLoadPreset)));
        top.Children.Add(Group("Запись", Row(bWrite, bSavePreset, bSaveFile)));
        top.Children.Add(Row(new TextBlock { Text = "Блок:", VerticalAlignment = VerticalAlignment.Center }, udBlock, lBaseChannel));

        var tabs = new TabControl { Margin = new Thickness(12, 6) };
        tabs.Items.Add(new TabItem { Header = "Каналы", Content = _hostChannels });
        tabs.Items.Add(new TabItem { Header = "Группы", Content = _hostGroups });
        tabs.Items.Add(new TabItem { Header = "Картины", Content = _hostPictures });
        if(IsColor)
            tabs.Items.Add(new TabItem { Header = "Кнопки", Content = _hostButtons });
        tabs.Items.Add(new TabItem { Header = "Параметры", Content = BuildSettingsTab() });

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
        bDefault.Click += (_, _) => LoadConfig(LiveConfigDefaults.CreateControlDefault((int)(udBlock.Value ?? 1), IsColor));
        bClose.Click += (_, _) => Close();
        bRead.Click += async (_, _) => await ReadAsync();
        bWrite.Click += async (_, _) => await WriteAsync();
        bOpenFile.Click += async (_, _) => await OpenFileAsync();
        bSaveFile.Click += async (_, _) => await SaveFileAsync();
        bLoadPreset.Click += async (_, _) => await LoadPresetAsync();
        bSavePreset.Click += async (_, _) => await SavePresetAsync();
    }

    private Control BuildSettingsTab()
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("260,Auto"), RowSpacing = 8, Margin = new Thickness(16) };

        NumericUpDown AddRow(string label, decimal min, decimal max, decimal value, decimal step = 1)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int r = table.RowDefinitions.Count - 1;
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            var num = new NumericUpDown { Minimum = min, Maximum = max, Value = value, Increment = step, FormatString = "0", Width = 140 };
            Grid.SetRow(lbl, r); Grid.SetRow(num, r); Grid.SetColumn(num, 1);
            table.Children.Add(lbl); table.Children.Add(num);
            return num;
        }

        udPriority = AddRow("Приоритет", 0, 254, 5);
        udPicSwitch = AddRow("Переход между картинами, мс", 0, 20000, 0, 10);
        udPageCount = AddRow("Число страниц", 1, 255, 1);
        udSwapX = AddRow("Поменять ось X сенсора (0-1)", 0, 1, 0);
        udSwapY = AddRow("Поменять ось Y сенсора (0-1)", 0, 1, 0);
        udBrightness = AddRow("Яркость, %", 0, 100, 100);
        udBrightnessSleep = AddRow("Яркость при сне, %", 0, 100, 100);
        udSleepTimeout = AddRow("Время до сна, с", 0, 120, 0);

        return new ScrollViewer { Content = table };
    }

    private Task Info(string text) => Dialogs.Message(this, text, Title ?? "");

    private void SetGrids(List<LiveControlChannelCfg> ch, List<LiveControlGroupCfg> gr,
                          List<LiveControlPictureCfg> pic, List<LiveControlButtonCfg> btn)
    {
        Channels = new EditableGrid<LiveControlChannelCfg>(ch, createItem: null, allowRemove: false);
        Channels.AddText("№", "Local", readOnly: true).AddText("Имя", "Name").AddText("ADLDC-номер", "Index")
            .AddCombo("Тип", "Type", new[]
            {
                new ComboItem((int)ChannelType.CHTYPE_NONE, "Нет"),
                new ComboItem((int)ChannelType.CHTYPE_CHANNEL, "Канал"),
                new ComboItem((int)ChannelType.CHTYPE_GROUP, "Группа"),
                new ComboItem((int)ChannelType.CHTYPE_PICTURE, "Картина")
            });
        _hostChannels.Content = Channels;

        EditableGrid<LiveControlGroupCfg>? groups = null;
        groups = Groups = new EditableGrid<LiveControlGroupCfg>(gr,
            () => new LiveControlGroupCfg { Local = groups!.Next(x => x.Local), Index = groups.Next(x => x.Index) });
        groups.AddText("№", "Local", readOnly: true).AddText("Индекс", "Index").AddText("Каналы", "ChannelsText");
        _hostGroups.Content = groups;

        EditableGrid<LiveControlPictureCfg>? pictures = null;
        pictures = Pictures = new EditableGrid<LiveControlPictureCfg>(pic,
            () => new LiveControlPictureCfg { Local = pictures!.Next(x => x.Local) });
        pictures.AddText("№", "Local", readOnly: true).AddText("Имя", "Name");
        _hostPictures.Content = pictures;

        EditableGrid<LiveControlButtonCfg>? buttons = null;
        buttons = Buttons = new EditableGrid<LiveControlButtonCfg>(btn,
            () => new LiveControlButtonCfg { Local = buttons!.Next(x => x.Local) });
        buttons.AddText("№", "Local", readOnly: true).AddText("Стр.", "Page").AddText("Канал", "LocalChannel")
            .AddText("X", "PosX").AddText("Y", "PosY").AddText("Иконка", "Icon").AddText("Цвет", "Color");
        _hostButtons.Content = buttons;
    }

    private void OnLoaded()
    {
        int block = HasDevice ? Device!.Block : 1;
        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, block));

        var preset = Store?.GetCurrentPreset(DbKey);
        if(preset?.Control != null)
        {
            LoadConfig(preset.Control);
            lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
        }
        else
        {
            LoadConfig(LiveConfigDefaults.CreateControlDefault(block, IsColor));
        }
        UpdatePresetButton();
    }

    private void UpdateBaseChannel()
    {
        int block = (int)(udBlock.Value ?? 1);
        int baseCh = 1 + (block - 1) * LiveConfigDefaults.ChannelsPerBlock;
        lBaseChannel.Text = $"Блок {block}: базовый канал {baseCh}";
    }

    private static LiveControlChannelCfg CloneChannel(LiveControlChannelCfg c) => new()
    { Local = c.Local, Name = c.Name, Index = c.Index, Type = c.Type };

    private static LiveControlGroupCfg CloneGroup(LiveControlGroupCfg g) => new()
    { Local = g.Local, Index = g.Index, Channels = g.Channels?.ToList() ?? new List<int>() };

    private static LiveControlPictureCfg ClonePicture(LiveControlPictureCfg p) => new()
    { Local = p.Local, Name = p.Name };

    private static LiveControlButtonCfg CloneButton(LiveControlButtonCfg b) => new()
    { Local = b.Local, Page = b.Page, LocalChannel = b.LocalChannel, PosX = b.PosX, PosY = b.PosY, Icon = b.Icon, Color = b.Color };

    private static void SetUpDown(NumericUpDown ud, int value) =>
        ud.Value = Math.Max(ud.Minimum, Math.Min(ud.Maximum, value));

    private void LoadConfig(LiveControlConfig cfg)
    {
        SetGrids(
            cfg.Channels.OrderBy(c => c.Local).Select(CloneChannel).ToList(),
            cfg.Groups.OrderBy(g => g.Local).Select(CloneGroup).ToList(),
            cfg.Pictures.OrderBy(p => p.Local).Select(ClonePicture).ToList(),
            IsColor ? cfg.Buttons.OrderBy(b => b.Local).Select(CloneButton).ToList() : new());

        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, cfg.Block));
        SetUpDown(udPriority, cfg.Priority);
        SetUpDown(udPicSwitch, cfg.PictureSwitchTime);
        SetUpDown(udPageCount, cfg.PageCount);
        SetUpDown(udSwapX, cfg.SwapX);
        SetUpDown(udSwapY, cfg.SwapY);
        SetUpDown(udBrightness, cfg.Brightness);
        SetUpDown(udBrightnessSleep, cfg.BrightnessSleep);
        SetUpDown(udSleepTimeout, cfg.SleepTimeout);

        UpdateBaseChannel();
        lStatus.Text = $"Загружено: {Channels.Items.Count} каналов, {Groups.Items.Count} групп, {Pictures.Items.Count} картин" +
                       (IsColor ? $", {Buttons.Items.Count} кнопок" : "");
    }

    private LiveControlConfig BuildConfig()
    {
        Channels.Commit(); Groups.Commit(); Pictures.Commit(); Buttons.Commit();

        return new LiveControlConfig
        {
            Block = (int)(udBlock.Value ?? 1),
            Priority = (int)(udPriority.Value ?? 0),
            PictureSwitchTime = (int)(udPicSwitch.Value ?? 0),
            PageCount = (int)(udPageCount.Value ?? 1),
            SwapX = (int)(udSwapX.Value ?? 0),
            SwapY = (int)(udSwapY.Value ?? 0),
            Brightness = (int)(udBrightness.Value ?? 0),
            BrightnessSleep = (int)(udBrightnessSleep.Value ?? 0),
            SleepTimeout = (int)(udSleepTimeout.Value ?? 0),
            Channels = Channels.Items.Select(CloneChannel).ToList(),
            Groups = Groups.Items.Select(CloneGroup).ToList(),
            Pictures = Pictures.Items.Select(ClonePicture).ToList(),
            Buttons = Buttons.Items.Select(CloneButton).ToList()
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
        if(!HasDevice) { await Info("Нет устройства."); return; }

        SetBusy(true, $"Чтение с устройства {Device!.Endpoint}…");
        bool sent = Svc.ReadControlConfig(Device, (dev, cfg, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(_closed) return;
                SetBusy(false, ok
                    ? "Конфигурация прочитана с устройства"
                    : "Не удалось прочитать конфигурацию с устройства (таймаут).");
                if(ok) LoadConfig(cfg);
            }));
        if(!sent)
        {
            SetBusy(false, "Не удалось отправить запрос.");
            await Info("Не удалось отправить запрос.");
        }
    }

    private async Task WriteAsync()
    {
        if(!HasDevice) { await Info("Нет устройства."); return; }

        var cfg = BuildConfig();
        SetBusy(true, $"Запись на устройство {Device!.Endpoint}…");
        bool sent = Svc.WriteControlConfig(Device, cfg, (dev, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(_closed) return;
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
        var file = await FileDialogs.OpenFile(this, "Открыть конфигурацию", FileDialogs.Json, FileDialogs.All);
        if(file == null) return;

        try
        {
            var cfg = JsonSerializer.Deserialize<LiveControlConfig>(await FileDialogs.ReadAllText(file));
            if(cfg == null) throw new Exception("Пустой файл.");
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
        var file = await FileDialogs.SaveFile(this, "Сохранить конфигурацию", "pu-config.json", "json", FileDialogs.Json);
        if(file == null) return;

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
        if(preset?.Control == null)
        {
            await Info("Нет текущего пресета для этого устройства.");
            return;
        }
        LoadConfig(preset.Control);
        lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
    }

    private async Task SavePresetAsync()
    {
        if(Store == null) return;

        string? name = await Dialogs.Prompt(this, "Имя пресета",
            Store.GetCurrentPreset(DbKey)?.PresetName ?? $"Конфигурация {Device?.Name ?? "ПУ"} блок {(int)(udBlock.Value ?? 1)}");
        if(name == null) return;
        name = name.Trim();
        if(name.Length == 0) return;

        var existing = Store.GetCurrentPreset(DbKey)
                       ?? Store.GetPresets(DbKey).FirstOrDefault(p => p.PresetName == name);

        var preset = new DeviceConfigPreset
        {
            Id = existing?.Id ?? Guid.NewGuid(),
            DeviceUuid = DbKey,
            DeviceType = IsColor ? LiveDeviceTypes.ControlPanel : LiveDeviceTypes.Control,
            DeviceName = Device?.Name ?? "ПУ",
            PresetName = name,
            Block = (int)(udBlock.Value ?? 1),
            IsCurrent = true,
            Control = BuildConfig()
        };
        Store.AddOrUpdatePreset(preset);
        Store.SetCurrent(DbKey, preset.Id);
        Store.Save();

        UpdatePresetButton();
        lStatus.Text = "Пресет «" + name + "» сохранён в базе " + Store.Location;
    }
}
