using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using AdlpLib.Core;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.PU;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>Редактирование параметров устройства EXEC (IKB/DIM) и цветного ПУ.</summary>
public sealed class EditDeviceParametersForm : Window
{
    private readonly TextBox NameTextBox = new();
    private readonly TextBox MacTextBox = new();
    private readonly TextBox IpTextBox = new();
    private readonly TextBox MaskTextBox = new();
    private readonly TabControl tablesTab = new();

    private EditableGrid<LiveChannelCfg>? _execChannels;
    private EditableGrid<LiveStreamCfg>? _execStreams;
    private EditableGrid<LiveIgmpAddressCfg>? _igmpAddresses;
    private NumericUpDown? udDimmerBlock, udDimmerStartChannel, udDimmerTargetTemperature, udDimmerStatusTransport;
    private TextBox? txtDimmerName, txtArtnetNet2Address, txtArtnetNet2Netmask, txtArtnetNet10Address, txtArtnetNet10Netmask, txtDimmerStatusMulticast;
    private CheckBox? chkArtnetNet2Enabled, chkArtnetNet10Enabled;
    private EditableGrid<LiveControlChannelCfg>? _puChannels;
    private EditableGrid<LiveControlGroupCfg>? _groups;
    private EditableGrid<LiveControlPictureCfg>? _pictures;
    private EditableGrid<LiveControlButtonCfg>? _buttons;

    private NumericUpDown? udPriority, udPicSwitch, udPageCount, udSwapX, udSwapY, udBrightness, udBrightnessSleep, udSleepTimeout;

    public DeviceConfigDtoBase CurrentDevice { get; set; }

    public EditDeviceParametersForm(DeviceConfigDtoBase newDevice)
    {
        CurrentDevice = newDevice;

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

        BuildLayout();
        LoadAllTabs();
    }

    private void BuildLayout()
    {
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("90,*"), RowSpacing = 6, Margin = new Thickness(12, 12, 12, 6) };
        void Row(string label, TextBox tb)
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

                _execStreams = new EditableGrid<LiveStreamCfg>(
                    exec.Streams ?? new List<LiveStreamCfg>(),
                    createItem: null,
                    allowRemove: false);
                _execStreams
                    .AddText("№", "Index", readOnly: true)
                    .AddText("Протокол", "Protocol")
                    .AddText("Вселенная", "Universe")
                    .AddText("Начальный адрес", "Address");
                AddTab("Потоки", _execStreams);

                if (exec is Dimmer220ConfigDto dimmer)
                {
                    AddTab("DIM220", BuildDim220ParametersTab(dimmer));

                    EditableGrid<LiveIgmpAddressCfg>? igmp = null;
                    igmp = _igmpAddresses = new EditableGrid<LiveIgmpAddressCfg>(
                        dimmer.IgmpAddresses ?? new List<LiveIgmpAddressCfg>(),
                        () => new LiveIgmpAddressCfg
                        {
                            Index = igmp!.Next(x => x.Index),
                            Address = "0.0.0.0"
                        });
                    igmp.AddText("№", "Index", readOnly: true)
                        .AddText("Multicast-адрес", "Address");
                    AddTab("IGMP", igmp);
                }
                break;
            }
        }
    }

    /// <summary>Создаёт вкладку параметров DIM220.</summary>
    private Control BuildDim220ParametersTab(Dimmer220ConfigDto dimmer)
    {
        var panel = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(12)
        };

        var table = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("260,*"),
            RowSpacing = 8
        };

        void AddTextRow(string label, string value, Action<TextBox> assign)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var row = table.RowDefinitions.Count - 1;
            var caption = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center
            };
            var input = new TextBox { Text = value ?? string.Empty };
            Grid.SetRow(caption, row);
            Grid.SetRow(input, row);
            Grid.SetColumn(input, 1);
            table.Children.Add(caption);
            table.Children.Add(input);
            assign(input);
        }

        void AddNumberRow(string label, int value, int min, int max, Action<NumericUpDown> assign)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var row = table.RowDefinitions.Count - 1;
            var caption = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center
            };
            var input = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, value)),
                Increment = 1,
                FormatString = "0",
                Width = 160
            };
            Grid.SetRow(caption, row);
            Grid.SetRow(input, row);
            Grid.SetColumn(input, 1);
            table.Children.Add(caption);
            table.Children.Add(input);
            assign(input);
        }

        AddTextRow("Имя устройства:", dimmer.DeviceName, x => txtDimmerName = x);
        AddNumberRow("Номер блока (DeviceBlock):", dimmer.DeviceBlock, 1, 65535, x => udDimmerBlock = x);
        AddNumberRow("Базовый канал:", int.TryParse(dimmer.BaseChannel, out var start) ? start : 1,
            1, 512, x => udDimmerStartChannel = x);
        AddNumberRow("Целевая температура, °C:", dimmer.TargetTemperature, 0, 60,
            x => udDimmerTargetTemperature = x);

        panel.Children.Add(table);
        panel.Children.Add(new TextBlock
        {
            Text = "Art-Net",
            FontWeight = Avalonia.Media.FontWeight.Bold,
            Margin = new Thickness(0, 8, 0, 0)
        });

        chkArtnetNet2Enabled = new CheckBox
        {
            Content = "Включить Art-Net 2.x",
            IsChecked = dimmer.ArtnetNet2Enabled
        };
        chkArtnetNet10Enabled = new CheckBox
        {
            Content = "Включить Art-Net 10.x",
            IsChecked = dimmer.ArtnetNet10Enabled
        };
        panel.Children.Add(chkArtnetNet2Enabled);
        panel.Children.Add(chkArtnetNet10Enabled);

        var artnet = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("260,*"),
            RowSpacing = 8
        };
        void AddArtNetRow(string label, string value, Action<TextBox> assign)
        {
            artnet.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var row = artnet.RowDefinitions.Count - 1;
            var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            var input = new TextBox { Text = value ?? string.Empty };
            Grid.SetRow(caption, row);
            Grid.SetRow(input, row);
            Grid.SetColumn(input, 1);
            artnet.Children.Add(caption);
            artnet.Children.Add(input);
            assign(input);
        }

        AddArtNetRow("Art-Net 2.x — IP:", dimmer.ArtnetNet2Address, x => txtArtnetNet2Address = x);
        AddArtNetRow("Art-Net 2.x — маска:", dimmer.ArtnetNet2Netmask, x => txtArtnetNet2Netmask = x);
        AddArtNetRow("Art-Net 10.x — IP:", dimmer.ArtnetNet10Address, x => txtArtnetNet10Address = x);
        AddArtNetRow("Art-Net 10.x — маска:", dimmer.ArtnetNet10Netmask, x => txtArtnetNet10Netmask = x);
        panel.Children.Add(artnet);

        panel.Children.Add(new TextBlock
        {
            Text = "Транспорт статусов",
            FontWeight = Avalonia.Media.FontWeight.Bold,
            Margin = new Thickness(0, 8, 0, 0)
        });
        var statusTable = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("260,*"),
            RowSpacing = 8
        };
        statusTable.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        statusTable.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var transportLabel = new TextBlock
        {
            Text = "0 — Broadcast, 1 — Multicast:",
            VerticalAlignment = VerticalAlignment.Center
        };
        udDimmerStatusTransport = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 1,
            Value = Math.Max(0, Math.Min(1, dimmer.StatusTransport)),
            Increment = 1,
            FormatString = "0",
            Width = 160
        };
        var multicastLabel = new TextBlock
        {
            Text = "Multicast-адрес статусов:",
            VerticalAlignment = VerticalAlignment.Center
        };
        txtDimmerStatusMulticast = new TextBox
        {
            Text = dimmer.StatusMulticastAddress ?? string.Empty
        };

        Grid.SetRow(transportLabel, 0);
        Grid.SetRow(udDimmerStatusTransport, 0);
        Grid.SetColumn(udDimmerStatusTransport, 1);
        Grid.SetRow(multicastLabel, 1);
        Grid.SetRow(txtDimmerStatusMulticast, 1);
        Grid.SetColumn(txtDimmerStatusMulticast, 1);
        statusTable.Children.Add(transportLabel);
        statusTable.Children.Add(udDimmerStatusTransport);
        statusTable.Children.Add(multicastLabel);
        statusTable.Children.Add(txtDimmerStatusMulticast);
        panel.Children.Add(statusTable);

        return new ScrollViewer { Content = panel };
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
            _execStreams?.Commit();
            _igmpAddresses?.Commit();

            exec.Channels = _execChannels?.Items.ToList() ?? exec.Channels;
            exec.Streams = _execStreams?.Items.ToList() ?? exec.Streams;

            if (exec is Dimmer220ConfigDto dimmer)
            {
                dimmer.DeviceName = txtDimmerName?.Text ?? dimmer.DeviceName;
                dimmer.DeviceBlock = (int)(udDimmerBlock?.Value ?? dimmer.DeviceBlock);
                dimmer.BaseChannel = ((int)(udDimmerStartChannel?.Value ?? 1)).ToString();
                dimmer.TargetTemperature = (int)(udDimmerTargetTemperature?.Value ?? dimmer.TargetTemperature);
                dimmer.ArtnetNet2Enabled = chkArtnetNet2Enabled?.IsChecked ?? dimmer.ArtnetNet2Enabled;
                dimmer.ArtnetNet10Enabled = chkArtnetNet10Enabled?.IsChecked ?? dimmer.ArtnetNet10Enabled;
                dimmer.ArtnetNet2Address = txtArtnetNet2Address?.Text ?? dimmer.ArtnetNet2Address;
                dimmer.ArtnetNet2Netmask = txtArtnetNet2Netmask?.Text ?? dimmer.ArtnetNet2Netmask;
                dimmer.ArtnetNet10Address = txtArtnetNet10Address?.Text ?? dimmer.ArtnetNet10Address;
                dimmer.ArtnetNet10Netmask = txtArtnetNet10Netmask?.Text ?? dimmer.ArtnetNet10Netmask;
                dimmer.StatusTransport = (int)(udDimmerStatusTransport?.Value ?? dimmer.StatusTransport);
                dimmer.StatusMulticastAddress = txtDimmerStatusMulticast?.Text ?? dimmer.StatusMulticastAddress;
                dimmer.IgmpAddresses = _igmpAddresses?.Items.ToList() ?? dimmer.IgmpAddresses;
            }
        }

        Close(true);
    }
}
