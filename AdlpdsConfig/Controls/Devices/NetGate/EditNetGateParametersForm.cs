using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using AdlpLib.Configuration.Application;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices.NetGate;

/// <summary>Форма редактирования параметров устройства NetGate.</summary>
public sealed class EditNetGateParametersForm : Window
{
    private readonly DeviceConfigRepository _repository;

    /// <summary>Строка таблицы конвейеров (вместо CellFormatting с «псевдо-колонками» источников).</summary>
    private sealed class ConveyorView
    {
        public ConveyorView(NetGateConveyorCfg c) => Cfg = c;
        public NetGateConveyorCfg Cfg { get; }
        public int Local => Cfg.Local;
        public string SourceAView => Fmt(Cfg.SourceA);
        public string SourceBView => Fmt(Cfg.SourceB);
        public string SourceCView => Fmt(Cfg.SourceC);
        public string DestView => Fmt(Cfg.Destination);
        public int SourceSelect => Cfg.SourceSelect;
        public int SumType => Cfg.SumType;
        public int Frequency => Cfg.Frequency;
        public bool Recordable => Cfg.Recordable;
        public bool Timeouted => Cfg.Timeouted;
        public bool RdmEnabled => Cfg.RdmEnabled;
        public int SumBFrom => Cfg.SumBFrom;
        public int SumBTo => Cfg.SumBTo;
        public int SumCFrom => Cfg.SumCFrom;
        public int SumCTo => Cfg.SumCTo;
        private static string Fmt(NetGateSourceCfg? s) => s == null ? "нет 0" : $"{s.Protocol} {s.Universe}";
    }

    private readonly TextBox NameTextBox = new();
    private readonly TextBox MacTextBox = new();
    private readonly TextBox IpTextBox = new();
    private readonly TextBox MaskTextBox = new();
    private readonly TextBox GatewayTextBox = new();
    private readonly ComboBox _cbSid = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _btnManageSid = new() { Content = "Управление SID" };
    private readonly TabControl tablesTab = new();
    private readonly DataGrid ConveyorsGrid = new();
    private readonly ComboBox _cbConveyorCount = new() { ItemsSource = new[] { "4", "8" }, MinWidth = 80 };

    private readonly List<NetGateConveyorCfg> _conveyors = new();
    private EditableGrid<NetGateChannelCfg> _channels = null!;
    private EditableGrid<NetGatePictureCfg> _pictures = null!;
    private bool _initializing;

    /// <summary>Редактируемое устройство.</summary>
    public NetGateConfigDto CurrentDevice { get; set; }

    private sealed class SidComboItem
    {
        public string? Key { get; set; }
        public string Caption { get; set; } = string.Empty;
        public override string ToString() => Caption;
    }

    public EditNetGateParametersForm(NetGateConfigDto device, IReadOnlyList<ListSidEntity> sidRecords, DeviceConfigRepository repository)
    {
        _repository = repository;
        CurrentDevice = device ?? throw new ArgumentNullException(nameof(device));

        Title = "Параметры NetGate";
        Width = 960;
        Height = 740;
        MinWidth = 760;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        NameTextBox.Text = device.Name ?? string.Empty;
        MacTextBox.Text = device.Mac ?? string.Empty;
        IpTextBox.Text = device.Ip ?? string.Empty;
        MaskTextBox.Text = device.Mask ?? string.Empty;
        GatewayTextBox.Text = device.Gateway ?? string.Empty;

        BuildLayout();

        InputMasks.AttachMac(MacTextBox);
        InputMasks.AttachIpv4(IpTextBox);
        InputMasks.AttachIpv4(MaskTextBox);
        InputMasks.AttachIpv4(GatewayTextBox);

        LoadSidRecords(sidRecords ?? Array.Empty<ListSidEntity>(), device.PkListSid);
        LoadAllTabs();
    }

    private void BuildLayout()
    {
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*,Auto"), RowSpacing = 6, ColumnSpacing = 8, Margin = new Thickness(12, 12, 12, 6) };
        void Row(string label, Control c, Control? extra = null)
        {
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int r = fields.RowDefinitions.Count - 1;
            var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, r); Grid.SetRow(c, r); Grid.SetColumn(c, 1);
            fields.Children.Add(l); fields.Children.Add(c);
            if(extra != null) { Grid.SetRow(extra, r); Grid.SetColumn(extra, 2); fields.Children.Add(extra); }
        }
        Row("Название:", NameTextBox);
        Row("MAC:", MacTextBox);
        Row("IP:", IpTextBox);
        Row("Маска:", MaskTextBox);
        Row("Шлюз:", GatewayTextBox);
        Row("Список SID:", _cbSid, _btnManageSid);
        _btnManageSid.Click += async (_, _) => await ManageSidAsync();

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

    private void LoadSidRecords(IReadOnlyList<ListSidEntity> records, string? selectedKey)
    {
        var items = new List<SidComboItem> { new() { Key = null, Caption = "— Не назначен —" } };

        items.AddRange(records.Select(x => new SidComboItem
        {
            Key = x.PkListSid,
            Caption = $"{x.NameObjSid} ({x.PkListSid})"
        }));

        // Не теряем ранее сохранённый ключ, даже если вызывающий код
        // пока не передал полный список listSID.
        if(!string.IsNullOrWhiteSpace(selectedKey) &&
           !items.Any(x => string.Equals(x.Key, selectedKey, StringComparison.OrdinalIgnoreCase)))
        {
            items.Add(new SidComboItem { Key = selectedKey, Caption = $"Не найден в listSID ({selectedKey})" });
        }

        _cbSid.ItemsSource = items;
        int selectedIndex = items.FindIndex(x => string.Equals(x.Key, selectedKey, StringComparison.OrdinalIgnoreCase));
        _cbSid.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
    }

    private void AddTab(string title, Control content) =>
        tablesTab.Items.Add(new TabItem { Header = title, Content = content });

    // =====================================================================
    //  Загрузка вкладок
    // =====================================================================

    private static NetGateConveyorCfg NewConveyor(int local) => new()
    {
        Local = local,
        SourceA = new NetGateSourceCfg { Protocol = "sACN", Universe = local },
        SourceB = new NetGateSourceCfg { Protocol = "artnet", Universe = local - 1 },
        SourceC = new NetGateSourceCfg { Protocol = "artnet", Universe = local - 1 },
        Destination = new NetGateSourceCfg { Protocol = "dmx", Universe = local - 1 },
        SumBTo = 255,
        SumCFrom = 256,
        SumCTo = 511
    };

    private void LoadAllTabs()
    {
        _initializing = true;

        // --- Конвейеры ---
        _conveyors.AddRange((CurrentDevice.Conveyors ?? new List<NetGateConveyorCfg>()).OrderBy(c => c.Local));

        ConveyorsGrid.AutoGenerateColumns = false;
        ConveyorsGrid.IsReadOnly = true;
        ConveyorsGrid.SelectionMode = DataGridSelectionMode.Single;
        ConveyorsGrid.GridLinesVisibility = DataGridGridLinesVisibility.All;
        void Col(string header, string path, double w) => ConveyorsGrid.Columns.Add(new DataGridTextColumn
        {
            Header = header, Binding = new Binding(path), Width = new DataGridLength(w)
        });
        Col("№", nameof(ConveyorView.Local), 50);
        Col("Источник A", nameof(ConveyorView.SourceAView), 110);
        Col("Источник B", nameof(ConveyorView.SourceBView), 110);
        Col("Источник C", nameof(ConveyorView.SourceCView), 110);
        Col("Приёмник", nameof(ConveyorView.DestView), 110);
        Col("Выбор", nameof(ConveyorView.SourceSelect), 70);
        Col("Смешив.", nameof(ConveyorView.SumType), 80);
        Col("Частота", nameof(ConveyorView.Frequency), 80);
        Col("Запись", nameof(ConveyorView.Recordable), 70);
        Col("Таймаут", nameof(ConveyorView.Timeouted), 80);
        Col("RDM", nameof(ConveyorView.RdmEnabled), 60);
        Col("B от", nameof(ConveyorView.SumBFrom), 65);
        Col("B до", nameof(ConveyorView.SumBTo), 65);
        Col("C от", nameof(ConveyorView.SumCFrom), 65);
        Col("C до", nameof(ConveyorView.SumCTo), 65);
        ConveyorsGrid.DoubleTapped += async (_, _) => await EditConveyorAsync();

        // Количество конвейеров: допустимо только 4 или 8
        int current = _conveyors.Count;
        if(current != 4 && current != 8)
        {
            // Если значение не 4 и не 8 (например, из JSON пришло 0 или 6) — берём ближайшее допустимое
            current = current <= 4 ? 4 : 8;
            ResizeConveyors(current);
            CurrentDevice.ConveyorCount = current;
        }
        RefreshConveyors();

        var propsBtn = new Button { Content = "Свойства конвейера…" };
        propsBtn.Click += async (_, _) => await EditConveyorAsync();
        var countLabel = new TextBlock { Text = "Конвейеров:", VerticalAlignment = VerticalAlignment.Center };
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6) };
        top.Children.Add(propsBtn);
        top.Children.Add(countLabel);
        top.Children.Add(_cbConveyorCount);
        var convPanel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        convPanel.Children.Add(top);
        convPanel.Children.Add(ConveyorsGrid);
        AddTab("Конвейеры", convPanel);

        _cbConveyorCount.SelectedItem = current.ToString();
        _cbConveyorCount.SelectionChanged += (_, _) => ConveyorCountChanged();

        // --- Каналы ---
        _channels = new EditableGrid<NetGateChannelCfg>(
            (CurrentDevice.Channels ?? new List<NetGateChannelCfg>()).OrderBy(c => c.Local),
            () =>
            {
                int n = _channels.Next(x => x.Local);
                return new NetGateChannelCfg { Local = n, Index = n, Name = $"Канал {n}" };
            });
        _channels.AddText("№", "Local", readOnly: true).AddText("Имя", "Name").AddText("Индекс", "Index");
        AddTab("Каналы", _channels);

        // --- Картинки ---
        _pictures = new EditableGrid<NetGatePictureCfg>(
            (CurrentDevice.Pictures ?? new List<NetGatePictureCfg>()).OrderBy(p => p.Local),
            () => new NetGatePictureCfg { Local = _pictures.Next(x => x.Local) });
        _pictures.AddText("№", "Local", readOnly: true).AddText("Картина", "Picture")
            .AddText("Fade In, мс", "FadeIn").AddText("Fade Out, мс", "FadeOut")
            .AddText("Mux1", "Mux1").AddText("Mux2", "Mux2").AddText("Mux3", "Mux3").AddText("Mux4", "Mux4");
        AddTab("Картинки", _pictures);

        _initializing = false;
    }

    private void RefreshConveyors() =>
        ConveyorsGrid.ItemsSource = _conveyors.Select(c => new ConveyorView(c)).ToList();

    private void ResizeConveyors(int newCount)
    {
        while(_conveyors.Count < newCount)
            _conveyors.Add(NewConveyor(_conveyors.Count + 1));
        while(_conveyors.Count > newCount)
            _conveyors.RemoveAt(_conveyors.Count - 1);
    }

    private async Task EditConveyorAsync()
    {
        if(ConveyorsGrid.SelectedItem is not ConveyorView view) return;

        var dlg = new ConveyorPropertiesForm(view.Cfg);
        if(await dlg.ShowDialog<bool>(this))
            RefreshConveyors();
    }

    private void ConveyorCountChanged()
    {
        if(_initializing || _cbConveyorCount.SelectedItem == null) return;

        int newCount = int.Parse(_cbConveyorCount.SelectedItem.ToString()!);
        ResizeConveyors(newCount);
        CurrentDevice.ConveyorCount = newCount;
        RefreshConveyors();
    }

    // =====================================================================
    //  Валидация
    // =====================================================================

    public static bool IsValidMac(string mac)
    {
        if(string.IsNullOrWhiteSpace(mac)) return false;
        const string pattern = @"^([0-9A-Fa-f]{2}[:-]){5}([0-9A-Fa-f]{2})$|^([0-9A-Fa-f]{12})$";
        return Regex.IsMatch(mac, pattern);
    }

    public static bool IsValidIp(string ip)
    {
        if(string.IsNullOrWhiteSpace(ip)) return false;
        const string pattern = @"^((25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.){3}(25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)$";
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

    // =====================================================================
    //  Сохранение / отмена
    // =====================================================================

    private async Task SaveAsync()
    {
        Task Warn(string text) => Dialogs.Message(this, text, "Внимание");

        // 1. Имя
        if(string.IsNullOrWhiteSpace(NameTextBox.Text))
        {
            await Warn("Укажите название устройства.");
            NameTextBox.Focus();
            return;
        }

        // 2. MAC необязателен, но если указан — должен иметь корректный формат.
        if(!string.IsNullOrWhiteSpace(MacTextBox.Text) && !IsValidMac(MacTextBox.Text))
        {
            await Warn("Укажите корректный MAC-адрес или оставьте поле пустым.");
            MacTextBox.Focus();
            return;
        }

        // 3. IP
        if(string.IsNullOrWhiteSpace(IpTextBox.Text) || !IsValidIp(IpTextBox.Text))
        {
            await Warn("Укажите корректный IP-адрес.");
            IpTextBox.Focus();
            return;
        }

        // 4. Маска
        if(string.IsNullOrWhiteSpace(MaskTextBox.Text) || !IsValidMask(MaskTextBox.Text))
        {
            await Warn("Укажите корректную маску подсети.");
            MaskTextBox.Focus();
            return;
        }

        // 5. SID необязателен. Пустой выбор означает NULL в Devices.PKlistSID.

        // 6. Конвейеры: ровно 4 или 8, каждый полностью заполнен
        if(_conveyors.Count != 4 && _conveyors.Count != 8)
        {
            await Warn("Количество конвейеров должно быть 4 или 8.");
            return;
        }

        foreach(var cv in _conveyors)
        {
            if(cv.SourceA == null || cv.SourceB == null || cv.SourceC == null || cv.Destination == null)
            {
                await Warn($"Конвейер {cv.Local}: не все источники заполнены.");
                return;
            }

            if(string.IsNullOrWhiteSpace(cv.SourceA.Protocol) || string.IsNullOrWhiteSpace(cv.SourceB.Protocol) ||
               string.IsNullOrWhiteSpace(cv.SourceC.Protocol) || string.IsNullOrWhiteSpace(cv.Destination.Protocol))
            {
                await Warn($"Конвейер {cv.Local}: укажите протоколы для всех источников.");
                return;
            }

            if(cv.SumBFrom > cv.SumBTo || cv.SumCFrom > cv.SumCTo)
            {
                await Warn($"Конвейер {cv.Local}: диапазон «от/до» задан неверно.");
                return;
            }
        }

        // --- Всё ок, сохраняем ---
        _channels.Commit();
        _pictures.Commit();

        CurrentDevice.Name = NameTextBox.Text!.Trim();
        CurrentDevice.Mac = (MacTextBox.Text ?? "").Trim();
        CurrentDevice.Ip = IpTextBox.Text!.Trim();
        CurrentDevice.Mask = MaskTextBox.Text!.Trim();
        CurrentDevice.Gateway = (GatewayTextBox.Text ?? "").Trim();
        CurrentDevice.PkListSid = (_cbSid.SelectedItem as SidComboItem)?.Key;

        CurrentDevice.ConveyorCount = _conveyors.Count;
        CurrentDevice.Conveyors = _conveyors.ToList();
        CurrentDevice.Channels = _channels.Items.ToList();
        CurrentDevice.Pictures = _pictures.Items.ToList();

        Close(true);
    }

    private async Task ManageSidAsync()
    {
        var form = new ListSidManagerForm(_repository);
        await form.ShowDialog(this);

        var records = await _repository.GetListSidsAsync();
        LoadSidRecords(records, form.CreatedPkListSid ?? CurrentDevice.PkListSid);
    }
}
