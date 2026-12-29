using System.Net;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.Core;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.PU;

namespace AdlpdsConfig.Controls;

/// <summary>Окно чтения конфигурации устройства (из сети или из файла) перед сохранением в БД / на устройство.</summary>
public sealed partial class fConfSaver : Window
{
    private bool _loadedFromConfig;
    private bool _closed;

    public bool ConfigurationLoaded { get; private set; }

    private readonly AdlpdsService Svc;

    /// <summary>Репозиторий БД. Если null, выбор SID скрыт (сохранение в файл / запись на устройство).</summary>
    private readonly DeviceConfigRepository? _repo;

    /// <summary>SID, выбранный в списке при открытии формы (например, уже назначенный устройству).</summary>
    public string? InitialPkListSid { get; set; }

    /// <summary>listUUID, выбранный в списке при открытии формы (например, из загруженного файла).</summary>
    public string? InitialPkListUuid { get; set; }

    private bool UuidSupported => _repo?.SupportsListUuid == true;

    public Device CurrentDevice { get; set; }

    public string Mac { get; set; } = "";

    public DeviceConfigDtoBase? ResultConfig { get; private set; }

    // ----- Данные (вместо BindingList + DataGridView.DataSource) -----
    private EditableGrid<LiveChannelCfg>? _gridExec;
    private EditableGrid<LiveControlChannelCfg>? _gridPu;
    private List<LiveStreamCfg> Streams = new();
    private List<LiveIgmpAddressCfg> IgmpAddresses = new();
    private string DimmerCoreVersion = string.Empty;
    private EditableGrid<LiveIgmpAddressCfg>? _gridIgmp;
    private EditableGrid<LiveStreamCfg>? _gridStreams;
    private List<LiveControlGroupCfg> Groups = new();
    private List<LiveControlPictureCfg> Pictures = new();
    private List<LiveControlButtonCfg> Buttons = new();

    private List<LiveChannelCfg> ExecChannels => _gridExec?.Items.ToList() ?? new();
    private List<LiveControlChannelCfg> PuChannels => _gridPu?.Items.ToList() ?? new();

    // ----- Элементы управления -----
    private readonly TextBlock MacValue = new() { FontFamily = Mono, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox tbIp = new() { FontFamily = Mono, FontSize = 16, Width = 190 };
    private readonly TextBox tbMask = new() { FontFamily = Mono, FontSize = 16, Width = 190 };
    private readonly TextBox tbgw = new() { FontFamily = Mono, FontSize = 16, Width = 190 };
    private readonly NumericUpDown udBlock = new() { Minimum = 1, Maximum = 999, Value = 1, FormatString = "0", Width = 120, FontFamily = Mono };
    private readonly TextBlock BaseChannelValue = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock SidLabel = new() { Text = "SID:", VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox cbSid = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button btnManageSid = new() { Content = "..." };
    private readonly TextBlock UuidLabel = new() { Text = "UUID:", VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox cbUuid = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button btnManageUuid = new() { Content = "..." };
    private readonly TabControl tablesTab = new();
    private readonly ContentControl channelsHost = new();
    private TabItem? _paramTab;

    private NumericUpDown udPriority = null!, udPicSwitch = null!, udPageCount = null!, udSwapX = null!,
        udSwapY = null!, udBrightness = null!, udBrightnessSleep = null!, udSleepTimeout = null!;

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

    private static readonly Avalonia.Media.FontFamily Mono =
        new("Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

    private Task _initialSidLoad = Task.CompletedTask;

    internal fConfSaver(AdlpdsService svc, Device device, DeviceConfigRepository? repo = null)
    {
        Svc = svc;
        CurrentDevice = device;
        _repo = repo;

        Title = "Конфигурация устройства";
        Width = 680;
        Height = 720;
        MinWidth = 600;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        BuildLayout();

        bool sidEnabled = _repo != null;
        SidLabel.IsVisible = cbSid.IsVisible = btnManageSid.IsVisible = sidEnabled;

        bool uuidEnabled = _repo?.SupportsListUuid == true;
        UuidLabel.IsVisible = cbUuid.IsVisible = btnManageUuid.IsVisible = uuidEnabled;

        Opened += (_, _) => OnLoaded();
        Closed += (_, _) => _closed = true;
    }

    private void BuildLayout()
    {
        TextBlock Lbl(string t) => new() { Text = t, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("80,Auto,60,*,Auto"), RowSpacing = 8, ColumnSpacing = 8, Margin = new Thickness(12, 12, 12, 6) };
        for(int i = 0; i < 6; i++) head.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        void Put(Control c, int row, int col, int span = 1)
        {
            Grid.SetRow(c, row); Grid.SetColumn(c, col); if(span > 1) Grid.SetColumnSpan(c, span);
            head.Children.Add(c);
        }

        Put(Lbl("Mac:"), 0, 0); Put(MacValue, 0, 1, 2);
        Put(Lbl("IP:"), 1, 0); Put(tbIp, 1, 1);
        Put(SidLabel, 1, 2); Put(cbSid, 1, 3); Put(btnManageSid, 1, 4);
        Put(Lbl("Mask:"), 2, 0); Put(tbMask, 2, 1);
        Put(Lbl("Шлюз:"), 3, 0); Put(tbgw, 3, 1);
        Put(UuidLabel, 4, 0); Put(cbUuid, 4, 1, 3); Put(btnManageUuid, 4, 4);
        Put(Lbl("Блок:"), 5, 0);
        var blockRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        blockRow.Children.Add(udBlock);
        blockRow.Children.Add(new TextBlock { Text = "Базовый канал:", VerticalAlignment = VerticalAlignment.Center });
        blockRow.Children.Add(BaseChannelValue);
        Put(blockRow, 5, 1, 4);

        tablesTab.Items.Add(new TabItem { Header = "Каналы", Content = channelsHost });
        tablesTab.Margin = new Thickness(12, 6);

        var ok = new Button { Content = "Сохранить", MinWidth = 130, FontSize = 15, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        var cancel = new Button { Content = "Отмена", MinWidth = 130, FontSize = 15, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        ok.Click += async (_, _) => await OkAsync();
        cancel.Click += (_, _) => Close(false);
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(12) };
        Grid.SetColumn(ok, 2);
        bottom.Children.Add(cancel);
        bottom.Children.Add(ok);

        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(head);
        root.Children.Add(bottom);
        root.Children.Add(tablesTab);
        Content = root;

        tbIp.TextChanged += (_, _) => FormatIpLike(tbIp);
        tbMask.TextChanged += (_, _) => FormatIpLike(tbMask);
        udBlock.ValueChanged += (_, _) => BlockChanged();
        udDimmerStartChannel.ValueChanged += (_, _) => DimmerStartChannelChanged();
        btnManageSid.Click += async (_, _) => await ManageSidAsync();
        btnManageUuid.Click += async (_, _) => await ManageUuidAsync();
        cbSid.SelectionChanged += (_, _) => SidSelectionChanged();
    }

    // ------------------------------------------------------------------
    // SID и UUID, считанные с устройства (SystemId = SID, DeviceUUID = listUUID)
    // ------------------------------------------------------------------

    private void LoadDeviceIdentity()
    {
        if(_repo == null)
            return;

        Svc.ReadIdentity(CurrentDevice, (identity, ok) =>
        {
            Dispatcher.UIThread.Post(async () =>
            {
                if(_closed)
                    return;

                try
                {
                    await ApplyDeviceIdentityAsync(identity);
                }
                catch(Exception ex)
                {
                    if(!_closed)
                        await Dialogs.Message(this,
                            "Не удалось заполнить SID и UUID с устройства:\r\n" + ex.GetBaseException().Message,
                            Title ?? "");
                }
            });
        });
    }

    private async Task ApplyDeviceIdentityAsync(AdlpdsService.DeviceIdentity identity)
    {
        if(_repo == null)
            return;

        // Дожидаемся первичной загрузки списка SID, чтобы она не перезатёрла выбор.
        await _initialSidLoad;
        if(_closed)
            return;

        // SystemId 0 даёт допустимый SID 00000000.
        string? sid = identity.SystemId.ToString("X8");
        string? uuid = identity.Uuid != Guid.Empty
            ? identity.Uuid.ToString("D").ToUpperInvariant()
            : null;
        string? configType = ConfigTypeOrNull();

        bool uuidUsable = UuidSupported && configType != null;

        var knownUuid = uuidUsable && uuid != null ? await _repo.FindListUuidAsync(uuid) : null;
        if(_closed)
            return;

        // UUID уже есть в БД: SID берём из его записи, чтобы выбор был согласован.
        if(knownUuid != null)
        {
            string dbSid = knownUuid.FkListSid.Trim();

            if(sid != null && !string.Equals(sid, dbSid, StringComparison.OrdinalIgnoreCase))
            {
                await Dialogs.Message(this,
                    $"SystemId устройства ({sid}) не совпадает с SID в БД ({dbSid}) для UUID {uuid}.\r\n" +
                    $"Выбран SID из БД: {dbSid}.",
                    Title ?? "");
            }

            sid = dbSid;
        }

        bool sidExists = sid != null && await _repo.ListSidExistsAsync(sid);
        bool needSid = !sidExists;
        bool needUuid = uuidUsable && knownUuid == null;

        int deviceTypeId = needUuid ? await _repo.GetTaypeDeviceIdAsync(configType!) : 0;

        if(_closed)
            return;

        // Добавление в БД возможно только в MySQL.
        if((needSid || needUuid) && _repo.SupportsListUuid)
        {
            var notes = new List<string>();
            if(uuidUsable && uuid == null)
                notes.Add("UUID не удалось прочитать с устройства, введите его вручную или оставьте пустым.");
            if(!string.IsNullOrWhiteSpace(identity.Note))
                notes.Add(identity.Note);

            var dlg = new fDeviceIdentityDialog(
                $"{CurrentDevice.Name} {CurrentDevice.Endpoint?.Address}".Trim(),
                sid, !needSid,
                uuid, !needUuid, uuidUsable,
                "",
                deviceTypeId,
                string.Join("\r\n", notes));

            if(await dlg.ShowDialog<bool>(this))
            {
                await _repo.RegisterDeviceIdentityAsync(
                    dlg.Sid,
                    needUuid ? dlg.Uuid : null,
                    configType ?? "",
                    dlg.SidName,
                    dlg.Sn,
                    dlg.SidComment);

                sid = dlg.Sid;
                sidExists = true;

                if(needUuid)
                    uuid = dlg.Uuid;
            }

            if(_closed)
                return;
        }

        if(!sidExists || sid == null)
            return;

        InitialPkListUuid = uuid;
        await LoadSidsAsync(sid);

        if(UuidSupported && uuid != null && !_closed)
            await LoadUuidsAsync(uuid);
    }

    /// <summary>SN для записи listUUID, создаваемой по данным устройства (SN у устройства не читается).</summary>
    private static string BuildSnForNewDevice(string? uuid)
    {
        // 32 hex-символа UUID без дефисов: укладывается в лимит SN и уникален.
        return Guid.TryParse(uuid, out var g) ? g.ToString("N").ToUpperInvariant() : "";
    }

    // ------------------------------------------------------------------
    // Загрузка конфигурации (из файла или с устройства)
    // ------------------------------------------------------------------

    public void LoadFromConfig(PuColorConfigDto cfg)
    {
        _loadedFromConfig = true;
        ConfigurationLoaded = true;

        FillCommon(cfg);

        ShowPuChannels((cfg.Channels ?? new List<LiveControlChannelCfg>()).OrderBy(c => c.Local));
        if(cfg.Groups != null) Groups = cfg.Groups.OrderBy(g => g.Index).ToList();
        if(cfg.Pictures != null) Pictures = cfg.Pictures.ToList();
        if(cfg.Buttons != null) Buttons = cfg.Buttons.ToList();

        RebuildControlTabs();

        Clamp(udPriority, cfg.Priority);
        Clamp(udPicSwitch, cfg.PictureSwitchTime);
        Clamp(udPageCount, cfg.PageCount);
        Clamp(udSwapX, cfg.SwapX);
        Clamp(udSwapY, cfg.SwapY);
        Clamp(udBrightness, cfg.Brightness);
        Clamp(udBrightnessSleep, cfg.BrightnessSleep);
        Clamp(udSleepTimeout, cfg.SleepTimeout);

        UpdateBaseChannel();
    }

    private static void Clamp(NumericUpDown n, decimal value) =>
        n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, value));

    public void LoadFromConfig(ExecConfigDto cfg)
    {
        _loadedFromConfig = true;
        FillCommon(cfg);

        if(cfg.Channels != null)
        {
            int block = cfg.Block > 0 ? cfg.Block : (int)(udBlock.Value ?? 1);
            int baseCh = cfg is Dimmer220ConfigDto dimmerCfg &&
                         int.TryParse(dimmerCfg.BaseChannel, out var dimmerBase) && dimmerBase >= 1
                ? dimmerBase
                : 1 + (block - 1) * LiveConfigDefaults.ChannelsPerBlock;

            var channels = cfg.Channels.OrderBy(c => c.Local).ToList();
            foreach(var ch in channels)
                ch.GlobalIndex = baseCh + (ch.Local - 1);

            ShowExecChannels(channels);
        }

        Streams = cfg.Streams?.OrderBy(item => item.Index).Select(CloneStream).ToList() ?? new();
        if(cfg is Dimmer220ConfigDto dimmer)
        {
            DimmerCoreVersion = dimmer.CoreVersion ?? string.Empty;
            tbDimmerName.Text = dimmer.DeviceName ?? string.Empty;
            Clamp(udDimmerDeviceBlock, dimmer.DeviceBlock);
            Clamp(udDimmerStartChannel, int.TryParse(dimmer.BaseChannel, out var start) ? start : 1);
            Clamp(udDimmerTargetTemperature, dimmer.TargetTemperature);
            chkArtnetNet2Enabled.IsChecked = dimmer.ArtnetNet2Enabled;
            chkArtnetNet10Enabled.IsChecked = dimmer.ArtnetNet10Enabled;
            tbArtnetNet2Address.Text = dimmer.ArtnetNet2Address ?? "0.0.0.0";
            tbArtnetNet2Netmask.Text = dimmer.ArtnetNet2Netmask ?? "0.0.0.0";
            tbArtnetNet10Address.Text = dimmer.ArtnetNet10Address ?? "0.0.0.0";
            tbArtnetNet10Netmask.Text = dimmer.ArtnetNet10Netmask ?? "0.0.0.0";
            Clamp(udDimmerStatusTransport, dimmer.StatusTransport);
            tbDimmerStatusMulticast.Text = dimmer.StatusMulticastAddress ?? "0.0.0.0";
            IgmpAddresses = dimmer.IgmpAddresses?.OrderBy(item => item.Index).ToList() ?? new();
        }

        RebuildExecTabs();
        UpdateBaseChannel();
    }

    private void OnLoaded()
    {
        _initialSidLoad = LoadSidsAsync(InitialPkListSid);

        if(CurrentDevice == null || _loadedFromConfig)
            return;

        LoadMac();
        LoadIP();
        LoadMask();
        LoadGateway();
        LoadDeviceIdentity();

        string deviceType = CurrentDevice.Name ?? "";

        if(IsControlDeviceType(deviceType))
        {
            bool sent = Svc.ReadControlConfig(CurrentDevice, (dev, cfg, ok) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if(_closed)
                        return;

                    if(ok)
                        LoadConfig(cfg);
                    else
                        ConfigurationLoaded = false;
                });
            });

            if(!sent)
                ConfigurationLoaded = false;
        }
        else if(IsExecDeviceType(deviceType))
        {
            int count = CurrentDevice.Channels > 0
                ? CurrentDevice.Channels
                : LiveConfigDefaults.ChannelsPerBlock;

            bool sent = Svc.ReadExecConfig(CurrentDevice, count, 2, (dev, cfg, ok) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if(_closed)
                        return;

                    if(ok)
                        LoadConfig(cfg);
                    else
                        ConfigurationLoaded = false;
                });
            });

            if(!sent)
                ConfigurationLoaded = false;
        }
    }

    private static bool IsControlDeviceType(string type)
    {
        return LiveDeviceTypes.IsControl(type) ||
               type.Equals("PU6", StringComparison.OrdinalIgnoreCase) ||
               type.Equals("PUBW", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExecDeviceType(string type)
    {
        return LiveDeviceTypes.IsExec(type) ||
               type.Equals("EXEC", StringComparison.OrdinalIgnoreCase) ||
               type.Equals("DIM220", StringComparison.OrdinalIgnoreCase) ||
               type.Equals("DIMCABINET", StringComparison.OrdinalIgnoreCase);
    }

    private int BaseChannelForBlock() =>
        1 + ((int)(udBlock.Value ?? 1) - 1) * LiveConfigDefaults.ChannelsPerBlock;

    private int CurrentExecBaseChannel() =>
        LiveDeviceTypes.IsDim220(CurrentDevice.Name)
            ? Math.Max(1, (int)(udDimmerStartChannel.Value ?? 1))
            : BaseChannelForBlock();

    private void DimmerStartChannelChanged()
    {
        if(!LiveDeviceTypes.IsDim220(CurrentDevice.Name))
            return;

        UpdateBaseChannel();
        if(_gridExec == null)
            return;

        _gridExec.Commit();
        var items = _gridExec.Items.ToList();
        foreach(var channel in items)
            channel.GlobalIndex = CurrentExecBaseChannel() + channel.Local - 1;
        ShowExecChannels(items);
    }

    private void BlockChanged()
    {
        UpdateBaseChannel();
        int baseCh = CurrentExecBaseChannel();

        if(_gridExec != null && _gridExec.Items.Count > 0)
        {
            var items = _gridExec.Items.ToList();
            foreach(var ch in items)
                ch.GlobalIndex = baseCh + (ch.Local - 1);

            ShowExecChannels(items); // перерисовать таблицу
        }

        if(_gridPu != null && _gridPu.Items.Count > 0)
        {
            var items = _gridPu.Items.ToList();
            foreach(var ch in items)
                ch.Index = baseCh + (ch.Local - 1);

            ShowPuChannels(items);
        }
    }

    // ----- Таблица каналов -----

    private void ShowExecChannels(IEnumerable<LiveChannelCfg> channels)
    {
        _gridPu = null;
        _gridExec = new EditableGrid<LiveChannelCfg>(channels, createItem: null, allowRemove: false);
        _gridExec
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
        channelsHost.Content = _gridExec;
    }

    private void ShowPuChannels(IEnumerable<LiveControlChannelCfg> channels)
    {
        _gridExec = null;
        _gridPu = new EditableGrid<LiveControlChannelCfg>(channels, createItem: null, allowRemove: false);
        _gridPu.AddText("№", "Local", readOnly: true)
            .AddText("Имя", "Name")
            .AddText("ADLDC-номер", "Index")
            .AddCombo("Тип", "Type", new[]
            {
                new ComboItem((int)ChannelType.CHTYPE_NONE, "Нет"),
                new ComboItem((int)ChannelType.CHTYPE_CHANNEL, "Канал"),
                new ComboItem((int)ChannelType.CHTYPE_GROUP, "Группа"),
                new ComboItem((int)ChannelType.CHTYPE_PICTURE, "Картина")
            });
        channelsHost.Content = _gridPu;
    }

    /// <summary>Таблица только для просмотра (в WinForms такие вкладки были ReadOnly).</summary>
    private static Control ReadOnlyTab<T>(IEnumerable<T> items, Action<EditableGrid<T>> columns) where T : class
    {
        var g = new EditableGrid<T>(items, createItem: null, allowRemove: false);
        g.Grid.IsReadOnly = true;
        columns(g);
        return g;
    }

    private void RebuildExtraTabs(Action<List<(string, Control)>> add)
    {
        while(tablesTab.Items.Count > 1)
            tablesTab.Items.RemoveAt(1);

        var tabs = new List<(string, Control)>();
        add(tabs);
        foreach(var (title, content) in tabs)
            tablesTab.Items.Add(new TabItem { Header = title, Content = content });
    }

    private void RebuildControlTabs()
    {
        RebuildExtraTabs(tabs =>
        {
            tabs.Add(("Группы", ReadOnlyTab(Groups, g => g.AddText("№", "Local").AddText("Индекс", "Index").AddText("Каналы", "ChannelsText"))));
            tabs.Add(("Картины", ReadOnlyTab(Pictures, g => g.AddText("№", "Local").AddText("Имя", "Name"))));
            tabs.Add(("Кнопки", ReadOnlyTab(Buttons, g => g.AddText("№", "Local").AddText("Стр.", "Page").AddText("Канал", "LocalChannel")
                .AddText("X", "PosX").AddText("Y", "PosY").AddText("Иконка", "Icon").AddText("Цвет", "Color"))));
        });

        _paramTab ??= BuildParametersTab();
        tablesTab.Items.Add(_paramTab);
    }

    private void LoadConfig(LiveExecConfig cfg)
    {
        int baseCh = LiveDeviceTypes.IsDim220(CurrentDevice.Name) && cfg.StartChannel >= 1
            ? cfg.StartChannel
            : 1 + (cfg.Block - 1) * LiveConfigDefaults.ChannelsPerBlock;

        var channels = cfg.Channels
            .OrderBy(c => c.Local)
            .Select(c =>
            {
                var clone = CloneChannel(c);
                clone.GlobalIndex = baseCh + (clone.Local - 1);
                return clone;
            })
            .ToList();

        Streams = cfg.Streams.OrderBy(s => s.Index).Select(CloneStream).ToList();

        foreach(var s in Streams)
        {
            var name = LiveConfigDefaults.ProtocolName(LiveConfigDefaults.StreamTypeFor(s.Protocol));
            if(name == "device")
                name = "нет";
            s.Protocol = name;
        }

        ShowExecChannels(channels);

        if(LiveDeviceTypes.IsDim220(CurrentDevice.Name))
        {
            DimmerCoreVersion = cfg.CoreVersion;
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
            IgmpAddresses = cfg.IgmpAddresses?.OrderBy(item => item.Index).ToList() ?? new();
        }

        RebuildExecTabs();

        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, CurrentDevice.Block));
        UpdateBaseChannel();

        ConfigurationLoaded = true;
    }

    private void RebuildExecTabs()
    {
        RebuildExtraTabs(tabs =>
        {
            if(LiveDeviceTypes.IsDim220(CurrentDevice.Name))
            {
                _gridStreams = new EditableGrid<LiveStreamCfg>(
                    Streams,
                    createItem: null,
                    allowRemove: false);
                _gridStreams
                    .AddText("№", "Index", readOnly: true)
                    .AddText("Протокол", "Protocol")
                    .AddText("Вселенная", "Universe")
                    .AddText("Начальный адрес", "Address");
                tabs.Add(("Потоки", _gridStreams));
                tabs.Add(("DIM220", BuildDimmerParametersTab()));
                tabs.Add(("IGMP", BuildIgmpTab()));
            }
            else
            {
                _gridStreams = null;
                tabs.Add(("Потоки", ReadOnlyTab(Streams, g =>
                    g.AddText("№", "Index").AddText("Протокол", "Protocol")
                     .AddText("Вселенная", "Universe").AddText("Адрес", "Address"))));
            }
        });
    }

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
            var caption = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(caption, row);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            table.Children.Add(caption);
            table.Children.Add(control);
        }

        AddRow("Версия ADLPDS:", new TextBlock { Text = DimmerCoreVersion, VerticalAlignment = VerticalAlignment.Center });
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
        EditableGrid<LiveIgmpAddressCfg>? grid = null;
        grid = _gridIgmp = new EditableGrid<LiveIgmpAddressCfg>(
            IgmpAddresses,
            createItem: null,
            allowRemove: false);
        grid.AddText("№", "Index", readOnly: true)
            .AddText("Multicast-адрес", "Address");
        return grid;
    }

    private void LoadConfig(LiveControlConfig cfg)
    {
        ShowPuChannels(cfg.Channels.OrderBy(c => c.Local).Select(CloneChannel).ToList());

        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, cfg.Block));

        Groups = cfg.Groups.OrderBy(g => g.Index).Select(CloneGroup).ToList();
        Pictures = cfg.Pictures.Select(ClonePicture).ToList();
        Buttons = cfg.Buttons.Select(CloneButton).ToList();

        RebuildControlTabs();
        UpdateBaseChannel();

        ConfigurationLoaded = true;
    }

    private TabItem BuildParametersTab()
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("260,Auto"), RowSpacing = 8, Margin = new Thickness(12) };

        NumericUpDown AddRow(string label, decimal value, decimal min, decimal max, decimal step = 1)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int r = table.RowDefinitions.Count - 1;
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            var num = new NumericUpDown
            {
                Minimum = min, Maximum = max, Increment = step, FormatString = "0", Width = 140,
                Value = Math.Max(min, Math.Min(max, value))
            };
            Grid.SetRow(lbl, r); Grid.SetRow(num, r); Grid.SetColumn(num, 1);
            table.Children.Add(lbl); table.Children.Add(num);
            return num;
        }

        udPriority = AddRow("Приоритет", 5, 0, 100);
        udPicSwitch = AddRow("Переход между картинами, мс", 0, 0, 60000, 10);
        udPageCount = AddRow("Число страниц", 1, 1, 255);
        udSwapX = AddRow("Поменять ось X сенсора (0-1)", 0, 0, 1);
        udSwapY = AddRow("Поменять ось Y сенсора (0-1)", 0, 0, 1);
        udBrightness = AddRow("Яркость, %", 100, 0, 100);
        udBrightnessSleep = AddRow("Яркость при сне, %", 100, 0, 100);
        udSleepTimeout = AddRow("Время до сна, с", 0, 0, 60000, 10);

        return new TabItem { Header = "Параметры", Content = new ScrollViewer { Content = table } };
    }

    private void UpdateBaseChannel() =>
        BaseChannelValue.Text = CurrentExecBaseChannel().ToString();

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

    private static LiveControlChannelCfg CloneChannel(LiveControlChannelCfg c) => new()
    {
        Local = c.Local, Name = c.Name, Index = c.Index, Type = c.Type
    };

    private static LiveControlGroupCfg CloneGroup(LiveControlGroupCfg g) => new()
    {
        Local = g.Local, Index = g.Index, Channels = g.Channels?.ToList() ?? new List<int>()
    };

    private static LiveControlPictureCfg ClonePicture(LiveControlPictureCfg p) => new()
    {
        Local = p.Local, Name = p.Name
    };

    private static LiveControlButtonCfg CloneButton(LiveControlButtonCfg b) => new()
    {
        Local = b.Local, Page = b.Page, LocalChannel = b.LocalChannel, PosX = b.PosX, PosY = b.PosY,
        Icon = b.Icon, Color = b.Color
    };

    // ------------------------------------------------------------------
    // Сетевые параметры устройства
    // ------------------------------------------------------------------

    private void LoadMac()
    {
        MacValue.Text = "";
        Svc.GetMac(CurrentDevice, (mac, ok) => Dispatcher.UIThread.Post(() =>
        {
            if(_closed) return;
            MacValue.Text = ok ? mac : "";
        }));
    }

    private void LoadIP()
    {
        tbIp.Text = "";
        Svc.GetIP(CurrentDevice, (ip, ok) => Dispatcher.UIThread.Post(() =>
        {
            if(_closed) return;
            tbIp.Text = ok ? (ip ?? "") : "";
        }));
    }

    private void LoadMask()
    {
        tbMask.Text = "";
        Svc.GetMask(CurrentDevice, (mask, ok) => Dispatcher.UIThread.Post(() =>
        {
            if(_closed) return;
            tbMask.Text = ok ? (mask ?? "") : "";
        }));
    }

    private void LoadGateway()
    {
        tbgw.Text = "";
        Svc.GetGateway(CurrentDevice, (gw, ok) => Dispatcher.UIThread.Post(() =>
        {
            if(_closed) return;
            tbgw.Text = ok ? (gw ?? "") : "";
        }));
    }

    private static bool IsValidIp(string? s)
    {
        if(!IPAddress.TryParse(s, out var ip))
            return false;

        return ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
    }

    private static bool IsValidNetmask(string? s)
    {
        if(!IPAddress.TryParse(s, out var ip) ||
           ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;

        var b = ip.GetAddressBytes();
        uint m = (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3];

        uint inv = ~m;
        return (inv & (inv + 1)) == 0;
    }

    /// <summary>Оставляет в поле только цифры и точки: 4 октета по ≤3 цифры, значение ≤ 255.</summary>
    private static void FormatIpLike(TextBox tb)
    {
        string s = tb.Text ?? "";

        var parts = s.Split('.')
                     .Select(x => new string(x.Where(char.IsDigit).ToArray()))
                     .Take(4)
                     .ToList();

        for(int i = 0; i < parts.Count; i++)
        {
            if(parts[i].Length > 3) parts[i] = parts[i].Substring(0, 3);
            if(int.TryParse(parts[i], out int v) && v > 255)
                parts[i] = "255";
        }

        string formatted = string.Join(".", parts);
        if(formatted != s)
        {
            int caret = tb.CaretIndex;
            tb.Text = formatted;
            tb.CaretIndex = Math.Min(caret, formatted.Length);
        }
    }

    // ------------------------------------------------------------------
    // Подтверждение
    // ------------------------------------------------------------------

    private async Task OkAsync()
    {
        if(!await ValidateInputsAsync())
            return;

        if(!_loadedFromConfig && !ConfigurationLoaded)
        {
            await Dialogs.Message(this, "Дождитесь успешного чтения конфигурации устройства.", Title ?? "");
            return;
        }

        _gridExec?.Commit();
        _gridPu?.Commit();
        _gridIgmp?.Commit();
        _gridStreams?.Commit();

        ResultConfig = BuildResult();
        Close(true);
    }

    private DeviceConfigDtoBase BuildResult()
    {
        string type = CurrentDevice.Name ?? "";

        if(IsControlDeviceType(type))
        {
            PuConfigDtoBase pu =
                type.Equals("PU", StringComparison.OrdinalIgnoreCase)
                    ? new PuColorConfigDto()
                    : type.Equals("PU6", StringComparison.OrdinalIgnoreCase)
                        ? new Pu6ConfigDto()
                        : new PuBWConfigDto();

            FillCommon(pu);

            if(_paramTab != null)
            {
                pu.Brightness = (int)(udBrightness.Value ?? 0);
                pu.BrightnessSleep = (int)(udBrightnessSleep.Value ?? 0);
                pu.PageCount = (int)(udPageCount.Value ?? 1);
                pu.PictureSwitchTime = (int)(udPicSwitch.Value ?? 0);
                pu.Priority = (int)(udPriority.Value ?? 0);
                pu.SleepTimeout = (int)(udSleepTimeout.Value ?? 0);
                pu.SwapX = (int)(udSwapX.Value ?? 0);
                pu.SwapY = (int)(udSwapY.Value ?? 0);
            }

            pu.Channels = PuChannels;
            pu.Groups = Groups.ToList();
            pu.Pictures = Pictures.ToList();

            pu.Buttons = pu is PuColorConfigDto
                ? Buttons.ToList()
                : new List<LiveControlButtonCfg>();

            return pu;
        }

        ExecConfigDto exec = type.ToUpperInvariant() switch
        {
            "IKB" => new IkbConfigDto(),
            "DIM220" => new Dimmer220ConfigDto(),
            "DIMCABINET" => new DimmerCabinetConfigDto(),
            _ => new ExecConfigDto()
        };

        FillCommon(exec);

        exec.BaseChannel = exec is Dimmer220ConfigDto
            ? ((int)(udDimmerStartChannel.Value ?? 1)).ToString()
            : BaseChannelValue.Text;
        exec.Channels = ExecChannels;
        exec.Streams = _gridStreams?.Items.ToList() ?? Streams.ToList();

        if(exec is Dimmer220ConfigDto dimmer)
        {
            dimmer.CoreVersion = DimmerCoreVersion;
            dimmer.DeviceName = tbDimmerName.Text ?? string.Empty;
            dimmer.DeviceBlock = (int)(udDimmerDeviceBlock.Value ?? 1);
            dimmer.TargetTemperature = (int)(udDimmerTargetTemperature.Value ?? 45);
            dimmer.ArtnetNet2Enabled = chkArtnetNet2Enabled.IsChecked ?? false;
            dimmer.ArtnetNet10Enabled = chkArtnetNet10Enabled.IsChecked ?? false;
            dimmer.ArtnetNet2Address = tbArtnetNet2Address.Text ?? "0.0.0.0";
            dimmer.ArtnetNet2Netmask = tbArtnetNet2Netmask.Text ?? "0.0.0.0";
            dimmer.ArtnetNet10Address = tbArtnetNet10Address.Text ?? "0.0.0.0";
            dimmer.ArtnetNet10Netmask = tbArtnetNet10Netmask.Text ?? "0.0.0.0";
            dimmer.StatusTransport = (int)(udDimmerStatusTransport.Value ?? 0);
            dimmer.StatusMulticastAddress = tbDimmerStatusMulticast.Text ?? "0.0.0.0";
            dimmer.IgmpAddresses = _gridIgmp?.Items.ToList() ?? IgmpAddresses.ToList();
        }

        return exec;
    }

    private void FillCommon(DeviceConfigDtoBase cfg)
    {
        cfg.Name = CurrentDevice.Name ?? "Device";
        cfg.Mac = MacValue.Text ?? "";
        cfg.Ip = tbIp.Text ?? "";
        cfg.Mask = tbMask.Text ?? "";
        cfg.Gateway = tbgw.Text ?? "";
        cfg.Block = (int)(udBlock.Value ?? 1);
        cfg.Uuid = CurrentDevice.Uuid == Guid.Empty
            ? null
            : CurrentDevice.Uuid;

        if(_repo != null)
        {
            cfg.PkListSid = SelectedSid;
            cfg.PkListUuid = SelectedUuid;
        }
    }

    private async Task<bool> ValidateInputsAsync()
    {
        if(!IsValidIp(tbIp.Text))
        {
            await Dialogs.Message(this, "Некорректный IP-адрес.\nОжидается: A.B.C.D", Title ?? "");
            tbIp.Focus();
            tbIp.SelectAll();
            return false;
        }

        if(!IsValidNetmask(tbMask.Text))
        {
            await Dialogs.Message(this, "Некорректная маска подсети.\nЕдиницы должны идти подряд: 255.255.255.0", Title ?? "");
            tbMask.Focus();
            tbMask.SelectAll();
            return false;
        }

        if(UuidSupported && string.IsNullOrEmpty(SelectedSid))
        {
            await Dialogs.Message(this, "Выберите SID (кнопка «...» открывает справочник).", Title ?? "");
            cbSid.Focus();
            return false;
        }

        if(UuidSupported && string.IsNullOrEmpty(SelectedUuid))
        {
            await Dialogs.Message(this, "Выберите UUID (кнопка «...» открывает форму создания по SN).", Title ?? "");
            cbUuid.Focus();
            return false;
        }

        return true;
    }
}

public static class ConfigFile
{
    public const string TypePropertyName = "configType";

    /// <summary>
    /// Читает значение "configType" из JSON без полной десериализации.
    /// Возвращает null, если поля нет или JSON битый.
    /// </summary>
    public static string? ReadConfigType(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty(TypePropertyName, out var p)
                ? p.GetString()
                : null;
        }
        catch(JsonException)
        {
            return null;
        }
    }
}
