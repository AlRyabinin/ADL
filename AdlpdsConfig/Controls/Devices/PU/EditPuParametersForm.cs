using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using AdlpLib.Configuration.Application;
using AdlpLib.Core;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>Редактирование параметров ПУ (6 / Ч/Б / цветной).</summary>
public sealed class EditPuParametersForm : Window
{
    private readonly DeviceConfigRepository _repository;

    private readonly TextBox _txtName = new();
    private readonly TextBox _txtMac = new();
    private readonly TextBox _txtIp = new();
    private readonly TextBox _txtMask = new();
    private readonly TextBox _txtGateway = new();
    private readonly ComboBox _cbSid = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _btnManageSid = new() { Content = "Управление…" };
    private readonly TabControl _tablesTab = new();

    private EditableGrid<LiveControlChannelCfg> _puChannels = null!;
    private EditableGrid<LiveControlGroupCfg> _groups = null!;
    private EditableGrid<LiveControlPictureCfg> _pictures = null!;
    private EditableGrid<LiveControlButtonCfg> _buttons = null!;

    private NumericUpDown _udPriority = null!, _udPicSwitch = null!, _udPageCount = null!, _udSwapX = null!,
        _udSwapY = null!, _udBrightness = null!, _udBrightnessSleep = null!, _udSleepTimeout = null!;

    public PuConfigDtoBase CurrentDevice { get; set; }

    public EditPuParametersForm(PuConfigDtoBase device, IReadOnlyList<ListSidEntity> sidRecords, DeviceConfigRepository repository)
    {
        _repository = repository;
        CurrentDevice = device;

        Title = device switch
        {
            Pu6ConfigDto => "Параметры ПУ 6",
            PuBWConfigDto => "Параметры ПУ Ч/Б",
            PuColorConfigDto => "Параметры Цветного ПУ",
            _ => "Параметры устройства"
        };
        Width = 820;
        Height = 740;
        MinWidth = 660;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _txtName.Text = device.Name ?? "";
        _txtMac.Text = device.Mac ?? "";
        _txtIp.Text = device.Ip ?? "";
        _txtMask.Text = device.Mask ?? "";
        _txtGateway.Text = device.Gateway ?? "";

        BuildLayout();

        InputMasks.AttachMac(_txtMac);
        InputMasks.AttachIpv4(_txtIp);
        InputMasks.AttachIpv4(_txtMask);
        InputMasks.AttachIpv4(_txtGateway);

        LoadSidRecords(sidRecords, device.PkListSid);
        LoadTabs();
        LoadData();
    }

    private void BuildLayout()
    {
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*,Auto"), RowSpacing = 6, ColumnSpacing = 8, Margin = new Thickness(12, 12, 12, 6) };
        void Row(string label, Control c, Control? extra = null)
        {
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int r = fields.RowDefinitions.Count - 1;
            var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, r);
            Grid.SetRow(c, r);
            Grid.SetColumn(c, 1);
            fields.Children.Add(l);
            fields.Children.Add(c);
            if(extra != null)
            {
                Grid.SetRow(extra, r);
                Grid.SetColumn(extra, 2);
                fields.Children.Add(extra);
            }
        }
        Row("Название:", _txtName);
        Row("MAC:", _txtMac);
        Row("IP:", _txtIp);
        Row("Маска:", _txtMask);
        Row("Шлюз:", _txtGateway);
        Row("Список SID:", _cbSid, _btnManageSid);

        _btnManageSid.Click += async (_, _) => await ManageSidAsync();

        var save = new Button { Content = "Сохранить", MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        var cancel = new Button { Content = "Отмена", MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        save.Click += async (_, _) => await SaveAsync();
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);

        _tablesTab.Margin = new Thickness(12, 6);

        var root = new DockPanel();
        DockPanel.SetDock(fields, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(fields);
        root.Children.Add(buttons);
        root.Children.Add(_tablesTab);
        Content = root;
    }

    private sealed class SidComboItem
    {
        public string? Key { get; set; }
        public string Caption { get; set; } = "";
        public override string ToString() => Caption;
    }

    private void LoadSidRecords(IReadOnlyList<ListSidEntity>? records, string? selectedKey)
    {
        var items = new List<SidComboItem>
        {
            new() { Key = null, Caption = "— Не назначен —" }
        };

        if(records != null)
        {
            items.AddRange(records.Select(x => new SidComboItem
            {
                Key = x.PkListSid?.Trim(),
                Caption = $"{x.NameObjSid} ({x.PkListSid})"
            }));
        }

        _cbSid.ItemsSource = items;

        int selectedIndex = items.FindIndex(x =>
            string.Equals(x.Key?.Trim(), selectedKey?.Trim(), StringComparison.OrdinalIgnoreCase));

        _cbSid.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
    }

    private void AddTab(string title, Control content) =>
        _tablesTab.Items.Add(new TabItem { Header = title, Content = content });

    private void LoadTabs()
    {
        _puChannels = new EditableGrid<LiveControlChannelCfg>(
            (CurrentDevice.Channels ?? new List<LiveControlChannelCfg>()).OrderBy(c => c.Local),
            () =>
            {
                int n = _puChannels.Next(x => x.Local);
                return new LiveControlChannelCfg { Local = n, Index = n, Name = $"Канал {n}", Type = 1 };
            });
        _puChannels.AddText("№", "Local", readOnly: true)
            .AddText("Имя", "Name")
            .AddText("ADLDC-номер", "Index")
            .AddCombo("Тип", "Type", new[]
            {
                new ComboItem((int)ChannelType.CHTYPE_NONE, "Нет"),
                new ComboItem((int)ChannelType.CHTYPE_CHANNEL, "Канал"),
                new ComboItem((int)ChannelType.CHTYPE_GROUP, "Группа"),
                new ComboItem((int)ChannelType.CHTYPE_PICTURE, "Картина")
            });
        AddTab("Каналы", _puChannels);

        _groups = new EditableGrid<LiveControlGroupCfg>(
            (CurrentDevice.Groups ?? new List<LiveControlGroupCfg>()).OrderBy(g => g.Local),
            () => new LiveControlGroupCfg { Local = _groups.Next(x => x.Local), Index = _groups.Next(x => x.Index) });
        _groups.AddText("№", "Local", readOnly: true).AddText("Индекс", "Index").AddText("Каналы", "ChannelsText");
        AddTab("Группы", _groups);

        _pictures = new EditableGrid<LiveControlPictureCfg>(
            CurrentDevice.Pictures ?? new List<LiveControlPictureCfg>(),
            () => new LiveControlPictureCfg { Local = _pictures.Next(x => x.Local) });
        _pictures.AddText("№", "Local", readOnly: true).AddText("Имя", "Name");
        AddTab("Картины", _pictures);

        _buttons = new EditableGrid<LiveControlButtonCfg>(
            CurrentDevice.Buttons ?? new List<LiveControlButtonCfg>(),
            () => new LiveControlButtonCfg { Local = _buttons.Next(x => x.Local) });
        _buttons.AddText("№", "Local", readOnly: true).AddText("Стр.", "Page").AddText("Канал", "LocalChannel")
            .AddText("X", "PosX").AddText("Y", "PosY").AddText("Иконка", "Icon").AddText("Цвет", "Color");
        AddTab("Кнопки", _buttons);

        AddTab("Параметры", BuildParametersTab());
    }

    private void LoadData()
    {
        SetNumericValue(_udPriority, CurrentDevice.Priority);
        SetNumericValue(_udPicSwitch, CurrentDevice.PictureSwitchTime);
        SetNumericValue(_udPageCount, CurrentDevice.PageCount);
        SetNumericValue(_udSwapX, CurrentDevice.SwapX);
        SetNumericValue(_udSwapY, CurrentDevice.SwapY);
        SetNumericValue(_udBrightness, CurrentDevice.Brightness);
        SetNumericValue(_udBrightnessSleep, CurrentDevice.BrightnessSleep);
        SetNumericValue(_udSleepTimeout, CurrentDevice.SleepTimeout);
    }

    private static void SetNumericValue(NumericUpDown n, decimal value) =>
        n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, value));

    private Control BuildParametersTab()
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("260,Auto"), RowSpacing = 8, Margin = new Thickness(20) };

        NumericUpDown AddRow(string label, decimal min, decimal max, decimal step = 1)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int r = table.RowDefinitions.Count - 1;
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            var num = new NumericUpDown { Minimum = min, Maximum = max, Increment = step, FormatString = "0", Width = 140, Value = min };
            Grid.SetRow(lbl, r);
            Grid.SetRow(num, r);
            Grid.SetColumn(num, 1);
            table.Children.Add(lbl);
            table.Children.Add(num);
            return num;
        }

        _udPriority = AddRow("Приоритет", 0, 100);
        _udPicSwitch = AddRow("Переход между картинами, мс", 0, 60000, 10);
        _udPageCount = AddRow("Число страниц", 1, 255);
        _udSwapX = AddRow("Поменять ось X сенсора (0-1)", 0, 1);
        _udSwapY = AddRow("Поменять ось Y сенсора (0-1)", 0, 1);
        _udBrightness = AddRow("Яркость, %", 0, 100);
        _udBrightnessSleep = AddRow("Яркость при сне, %", 0, 100);
        _udSleepTimeout = AddRow("Время до сна, с", 0, 60000, 10);

        return new ScrollViewer { Content = table };
    }

    private async Task SaveAsync()
    {
        // MAC не обязателен. Проверяем формат только если поле заполнено.
        if(!string.IsNullOrWhiteSpace(_txtMac.Text) && !IsValidMac(_txtMac.Text))
        {
            await Dialogs.Message(this, "Некорректный MAC-адрес!", "Ошибка");
            _txtMac.Focus();
            return;
        }
        if(!IsValidIp(_txtIp.Text ?? ""))
        {
            await Dialogs.Message(this, "Некорректный IP-адрес!", "Ошибка");
            _txtIp.Focus();
            return;
        }
        if(!IsValidMask(_txtMask.Text ?? ""))
        {
            await Dialogs.Message(this, "Некорректная маска!", "Ошибка");
            _txtMask.Focus();
            return;
        }

        _puChannels.Commit(); _groups.Commit(); _pictures.Commit(); _buttons.Commit();

        CurrentDevice.Name = _txtName.Text ?? "";
        CurrentDevice.Mac = _txtMac.Text ?? "";
        CurrentDevice.Ip = _txtIp.Text ?? "";
        CurrentDevice.Mask = _txtMask.Text ?? "";
        CurrentDevice.Gateway = _txtGateway.Text ?? "";
        CurrentDevice.PkListSid = (_cbSid.SelectedItem as SidComboItem)?.Key;

        CurrentDevice.Priority = (int)(_udPriority.Value ?? 0);
        CurrentDevice.PictureSwitchTime = (int)(_udPicSwitch.Value ?? 0);
        CurrentDevice.PageCount = (int)(_udPageCount.Value ?? 1);
        CurrentDevice.SwapX = (int)(_udSwapX.Value ?? 0);
        CurrentDevice.SwapY = (int)(_udSwapY.Value ?? 0);
        CurrentDevice.Brightness = (int)(_udBrightness.Value ?? 0);
        CurrentDevice.BrightnessSleep = (int)(_udBrightnessSleep.Value ?? 0);
        CurrentDevice.SleepTimeout = (int)(_udSleepTimeout.Value ?? 0);

        CurrentDevice.Groups = _groups.Items.ToList();
        CurrentDevice.Pictures = _pictures.Items.ToList();
        CurrentDevice.Buttons = _buttons.Items.ToList();
        CurrentDevice.Channels = _puChannels.Items.ToList();

        Close(true);
    }

    public static bool IsValidMac(string mac) => EditDeviceParametersForm.IsValidMac(mac);
    public static bool IsValidIp(string ip) => EditDeviceParametersForm.IsValidIp(ip);
    public static bool IsValidMask(string mask) => EditDeviceParametersForm.IsValidMask(mask);

    private async Task ManageSidAsync()
    {
        var form = new ListSidManagerForm(_repository);
        await form.ShowDialog(this);

        var records = await _repository.GetListSidsAsync();
        LoadSidRecords(records, form.CreatedPkListSid ?? CurrentDevice.PkListSid);
    }
}
