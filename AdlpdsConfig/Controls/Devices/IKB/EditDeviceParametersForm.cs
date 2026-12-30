using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using AdlpLib.Core;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Configuration.Application;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>Редактирование параметров устройства EXEC (IKB/DIM) и цветного ПУ.</summary>
public sealed class EditDeviceParametersForm : Window
{
    private readonly TextBox NameTextBox = new();
    private readonly TextBox MacTextBox = new();
    private readonly TextBox IpTextBox = new();
    private readonly TextBox MaskTextBox = new();
    private readonly NumericUpDown BlockNumeric = new()
    {
        Minimum = 1,
        Maximum = 999,
        FormatString = "0",
        Width = 120
    };
    private readonly DeviceIdentitySelector? _identitySelector;
    private readonly Func<DeviceConfigDtoBase, Task>? _saveAsync;
    private Task _identityLoadTask = Task.CompletedTask;
    private readonly TabControl tablesTab = new();

    private EditableGrid<LiveChannelCfg>? _execChannels;
    private EditableGrid<LiveControlChannelCfg>? _puChannels;
    private EditableGrid<LiveControlGroupCfg>? _groups;
    private EditableGrid<LiveControlPictureCfg>? _pictures;
    private EditableGrid<LiveControlButtonCfg>? _buttons;

    private NumericUpDown? udPriority, udPicSwitch, udPageCount, udSwapX, udSwapY, udBrightness, udBrightnessSleep, udSleepTimeout;

    public DeviceConfigDtoBase CurrentDevice { get; set; }

    public EditDeviceParametersForm(
        DeviceConfigDtoBase newDevice,
        DeviceConfigRepository? repository = null,
        Func<DeviceConfigDtoBase, Task>? saveAsync = null,
        bool blockAssignedByGroup = false)
    {
        CurrentDevice = newDevice;
        _identitySelector = repository != null
            ? new DeviceIdentitySelector(newDevice, repository)
            : null;
        _saveAsync = saveAsync;

        Title = "Параметры устройства";
        Width = 820;
        Height = 700;
        MinWidth = 640;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        NameTextBox.Text = string.IsNullOrEmpty(newDevice.Name) ? string.Empty : newDevice.Name;
        MacTextBox.Text = newDevice.Mac ?? "";
        IpTextBox.Text = newDevice.Ip ?? "";
        MaskTextBox.Text = newDevice.Mask ?? "";
        BlockNumeric.Value = Math.Max(BlockNumeric.Minimum, Math.Min(BlockNumeric.Maximum, newDevice.Block));
        BlockNumeric.IsEnabled = !blockAssignedByGroup;

        BuildLayout();

        InputMasks.AttachMac(MacTextBox);
        InputMasks.AttachIpv4(IpTextBox);
        InputMasks.AttachIpv4(MaskTextBox);

        LoadAllTabs();
        if(_identitySelector != null)
            Opened += (_, _) => _identityLoadTask = _identitySelector.LoadAsync(this);
    }

    private void BuildLayout()
    {
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("90,*"), RowSpacing = 6, Margin = new Thickness(12, 12, 12, 6) };
        void Row(string label, Control tb)
        {
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, fields.RowDefinitions.Count - 1);
            Grid.SetRow(tb, fields.RowDefinitions.Count - 1);
            Grid.SetColumn(tb, 1);
            fields.Children.Add(l);
            fields.Children.Add(tb);
        }
        Row("Название:", NameTextBox);
        Row("Mac:", MacTextBox);
        Row("Ip:", IpTextBox);
        Row("Mask:", MaskTextBox);
        Row("Блок:", BlockNumeric);

        if(_identitySelector != null)
        {
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int row = fields.RowDefinitions.Count - 1;
            var label = new TextBlock { Text = "SID / UUID:", VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, row);
            Grid.SetRow(_identitySelector.View, row);
            Grid.SetColumn(_identitySelector.View, 1);
            fields.Children.Add(label);
            fields.Children.Add(_identitySelector.View);
        }

        var save = new Button { Content = "Сохранить", MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        var cancel = new Button { Content = "Отмена", MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        save.Click += async (_, _) => await SaveAsync();
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);

        tablesTab.Margin = new Thickness(12, 6);

        var root = new DockPanel();
        DockPanel.SetDock(fields, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(fields);
        root.Children.Add(buttons);
        root.Children.Add(tablesTab);
        Content = root;
    }

    private void AddTab(string title, Control content) =>
        tablesTab.Items.Add(new TabItem { Header = title, Content = content });

    /// <summary>Загружает данные и создаёт вкладки в зависимости от типа устройства.</summary>
    private void LoadAllTabs()
    {
        switch(CurrentDevice)
        {
            case PuColorConfigDto pu:
            {
                _puChannels = new EditableGrid<LiveControlChannelCfg>(
                    (pu.Channels ?? new List<LiveControlChannelCfg>()).OrderBy(c => c.Local), createItem: null, allowRemove: false);
                SetupPuColumns(_puChannels);
                AddTab("Каналы", _puChannels);

                EditableGrid<LiveControlGroupCfg>? groups = null;
                groups = _groups = new EditableGrid<LiveControlGroupCfg>(
                    (pu.Groups ?? new List<LiveControlGroupCfg>()).OrderBy(g => g.Index),
                    () => new LiveControlGroupCfg { Local = groups!.Next(x => x.Local), Index = groups.Next(x => x.Index) });
                groups.AddText("№", "Local", readOnly: true).AddText("Индекс", "Index").AddText("Каналы", "ChannelsText");
                AddTab("Группы", groups);

                EditableGrid<LiveControlPictureCfg>? pictures = null;
                pictures = _pictures = new EditableGrid<LiveControlPictureCfg>(
                    pu.Pictures ?? new List<LiveControlPictureCfg>(),
                    () => new LiveControlPictureCfg { Local = pictures!.Next(x => x.Local) });
                pictures.AddText("№", "Local", readOnly: true).AddText("Имя", "Name");
                AddTab("Картины", pictures);

                EditableGrid<LiveControlButtonCfg>? buttons = null;
                buttons = _buttons = new EditableGrid<LiveControlButtonCfg>(
                    pu.Buttons ?? new List<LiveControlButtonCfg>(),
                    () => new LiveControlButtonCfg { Local = buttons!.Next(x => x.Local) });
                buttons.AddText("№", "Local", readOnly: true).AddText("Стр.", "Page").AddText("Канал", "LocalChannel")
                       .AddText("X", "PosX").AddText("Y", "PosY").AddText("Иконка", "Icon").AddText("Цвет", "Color");
                AddTab("Кнопки", buttons);

                AddTab("Параметры", BuildParametersTab(pu));
                break;
            }

            case ExecConfigDto exec:
            {
                _execChannels = new EditableGrid<LiveChannelCfg>(
                    (exec.Channels ?? new List<LiveChannelCfg>()).OrderBy(c => c.Local), createItem: null, allowRemove: false);
                _execChannels
                    .AddText("№", "Local", readOnly: true)
                    .AddText("Глобальный №", "GlobalIndex", readOnly: true)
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
                AddTab("Каналы", _execChannels);
                break;
            }
        }
    }

    private static void SetupPuColumns(EditableGrid<LiveControlChannelCfg> grid)
    {
        grid.AddText("№", "Local", readOnly: true)
            .AddText("Имя", "Name")
            .AddText("ADLDC-номер", "Index")
            .AddCombo("Тип", "Type", new[]
            {
                new ComboItem((int)ChannelType.CHTYPE_NONE, "Нет"),
                new ComboItem((int)ChannelType.CHTYPE_CHANNEL, "Канал"),
                new ComboItem((int)ChannelType.CHTYPE_GROUP, "Группа"),
                new ComboItem((int)ChannelType.CHTYPE_PICTURE, "Картина")
            });
    }

    private Control BuildParametersTab(PuColorConfigDto pu)
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("260,Auto"), RowSpacing = 8, Margin = new Thickness(12) };

        NumericUpDown AddRow(string label, decimal value, decimal min, decimal max, decimal step = 1)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            var num = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, value)),
                Increment = step,
                FormatString = "0",
                Width = 140
            };
            Grid.SetRow(lbl, table.RowDefinitions.Count - 1);
            Grid.SetRow(num, table.RowDefinitions.Count - 1);
            Grid.SetColumn(num, 1);
            table.Children.Add(lbl);
            table.Children.Add(num);
            return num;
        }

        udPriority = AddRow("Приоритет", pu.Priority, 0, 100);
        udPicSwitch = AddRow("Переход между картинами, мс", pu.PictureSwitchTime, 0, 60000, 10);
        udPageCount = AddRow("Число страниц", pu.PageCount, 1, 255);
        udSwapX = AddRow("Поменять ось X сенсора (0-1)", pu.SwapX, 0, 1);
        udSwapY = AddRow("Поменять ось Y сенсора (0-1)", pu.SwapY, 0, 1);
        udBrightness = AddRow("Яркость, %", pu.Brightness, 0, 100);
        udBrightnessSleep = AddRow("Яркость при сне, %", pu.BrightnessSleep, 0, 100);
        udSleepTimeout = AddRow("Время до сна, с", pu.SleepTimeout, 0, 60000, 10);

        return new ScrollViewer { Content = table };
    }

    public static bool IsValidMac(string mac)
    {
        if(string.IsNullOrWhiteSpace(mac)) return false;
        string pattern = @"^([0-9A-Fa-f]{2}[:-]){5}([0-9A-Fa-f]{2})$|^([0-9A-Fa-f]{12})$";
        return Regex.IsMatch(mac, pattern);
    }

    public static bool IsValidIp(string ip)
    {
        if(string.IsNullOrWhiteSpace(ip)) return false;
        string pattern = @"^((25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.){3}(25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)$";
        return Regex.IsMatch(ip, pattern);
    }

    public static bool IsValidMask(string mask)
    {
        if(!IsValidIp(mask)) return false;
        string[] parts = mask.Split('.');
        uint maskValue = 0;
        foreach(var part in parts) maskValue = (maskValue << 8) | byte.Parse(part);
        uint inverted = ~maskValue;
        return (inverted & (inverted + 1)) == 0;
    }

    // --- Сохранение ---
    private async Task SaveAsync()
    {
        if(_identitySelector != null)
        {
            await _identityLoadTask;
            if(!await _identitySelector.ApplySelectionAsync(this))
                return;
        }

        // В WinForms проверка выполнялась при уходе фокуса с поля; здесь — при сохранении.
        if(!IsValidMac(MacTextBox.Text ?? ""))
        {
            await Dialogs.Message(this, "Некорректный MAC-адрес!", "Ошибка");
            MacTextBox.Focus();
            return;
        }
        if(!IsValidIp(IpTextBox.Text ?? ""))
        {
            await Dialogs.Message(this, "Некорректный IP-адрес!", "Ошибка");
            IpTextBox.Focus();
            return;
        }
        if(!IsValidMask(MaskTextBox.Text ?? ""))
        {
            await Dialogs.Message(this, "Некорректная маска подсети! Пример: 255.255.255.0", "Ошибка");
            MaskTextBox.Focus();
            return;
        }

        CurrentDevice.Name = NameTextBox.Text ?? "";
        CurrentDevice.Mac = MacTextBox.Text ?? "";
        CurrentDevice.Ip = IpTextBox.Text ?? "";
        CurrentDevice.Mask = MaskTextBox.Text ?? "";
        CurrentDevice.Block = (int)(BlockNumeric.Value ?? 1);

        if(CurrentDevice is PuColorConfigDto pu)
        {
            _groups?.Commit(); _pictures?.Commit(); _buttons?.Commit(); _puChannels?.Commit();

            if(udPriority != null) pu.Priority = (int)(udPriority.Value ?? 0);
            if(udPicSwitch != null) pu.PictureSwitchTime = (int)(udPicSwitch.Value ?? 0);
            if(udPageCount != null) pu.PageCount = (int)(udPageCount.Value ?? 1);
            if(udSwapX != null) pu.SwapX = (int)(udSwapX.Value ?? 0);
            if(udSwapY != null) pu.SwapY = (int)(udSwapY.Value ?? 0);
            if(udBrightness != null) pu.Brightness = (int)(udBrightness.Value ?? 0);
            if(udBrightnessSleep != null) pu.BrightnessSleep = (int)(udBrightnessSleep.Value ?? 0);
            if(udSleepTimeout != null) pu.SleepTimeout = (int)(udSleepTimeout.Value ?? 0);

            pu.Groups = _groups?.Items.ToList() ?? pu.Groups;
            pu.Pictures = _pictures?.Items.ToList() ?? pu.Pictures;
            pu.Buttons = _buttons?.Items.ToList() ?? pu.Buttons;
            pu.Channels = _puChannels?.Items.ToList() ?? pu.Channels;
        }
        else if(CurrentDevice is ExecConfigDto exec)
        {
            _execChannels?.Commit();
            exec.Channels = _execChannels?.Items.ToList() ?? exec.Channels;
        }

        if(_saveAsync != null)
        {
            try
            {
                await _saveAsync(CurrentDevice);
            }
            catch(Exception ex)
            {
                await Dialogs.Message(
                    this,
                    "Не удалось сохранить устройство:\r\n" +
                    ex.GetBaseException().Message +
                    "\r\n\r\nОкно оставлено открытым. Исправьте данные и повторите сохранение.",
                    "Ошибка сохранения");
                return;
            }
        }

        Close(true);
    }
}
