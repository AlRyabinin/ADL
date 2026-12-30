using System.Net;
using System.Net.Sockets;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using AdlpdsConfig.Controls;
using AdlpdsConfig.Controls.Devices;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Core;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;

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
    private readonly DeviceConfigRepository? _repo;
    private readonly bool HasDevice;
    private bool _closed;

    private EditableGrid<LiveChannelCfg> Channels = null!;
    private EditableGrid<LiveStreamCfg> Streams = null!;
    private readonly ContentControl _channelsHost = new();
    private readonly ContentControl _streamsHost = new();
    private readonly bool IsDimmer220;
    private bool _offlineEditMode;
    private LiveExecConfig? _offlineInitialConfig;
    private DeviceConfigDtoBase? _offlineDevice;
    private Func<DeviceConfigDtoBase, LiveExecConfig, Task>? _offlineSaveAsync;

    /// <summary>Конфигурация, принятая пользователем в режиме редактирования из группы.</summary>
    public LiveExecConfig? ResultConfig { get; private set; }

    // Общие параметры устройства.
    private readonly TextBox tbSid = new() { Width = 260, MaxLength = 8 };
    private readonly TextBox tbUuid = new() { Width = 360, MaxLength = 36 };
    private readonly ComboBox cbSid = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
    private readonly ComboBox cbUuid = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
    private readonly Button btnManageSid = new() { Content = "..." };
    private readonly Button btnManageUuid = new() { Content = "..." };
    private readonly TextBox tbMac = new() { Width = 260, IsReadOnly = true };
    private readonly TextBox tbIp = new() { Width = 260 };
    private readonly TextBox tbMask = new() { Width = 260 };
    private readonly TextBox tbGateway = new() { Width = 260 };

    private Task _initialSidLoad = Task.CompletedTask;
    private int _uuidLoadVersion;
    private bool _loadingIdentitySelection;

    private bool UuidSupported => _repo?.SupportsListUuid == true;

    private sealed class SidComboItem
    {
        public string? Key { get; init; }
        public string Caption { get; init; } = "";
        public override string ToString() => Caption;
    }

    private sealed class UuidComboItem
    {
        public string? Key { get; init; }
        public string Caption { get; init; } = "";
        public override string ToString() => Caption;
    }

    private string? SelectedSid => (cbSid.SelectedItem as SidComboItem)?.Key?.Trim();
    private string? SelectedUuid => (cbUuid.SelectedItem as UuidComboItem)?.Key?.Trim();

    // Сохраняем прочитанные параметры DIM220 без отображения и редактирования в UI.
    private LiveExecConfig? _loadedDimmerConfig;

    private static readonly IReadOnlyList<StringComboItem> StreamProtocolItems = new[]
    {
        new StringComboItem("device", "Устройство"),
        new StringComboItem("нет", "Нет"),
        new StringComboItem("dmx", "DMX"),
        new StringComboItem("artnet", "Art-Net"),
        new StringComboItem("sACN", "sACN")
    };

    private static readonly IReadOnlyList<ComboItem> DimmerCurveItems = new[]
    {
        new ComboItem(0, "0 — Линейная"),
        new ComboItem(1, "1 — S-образная"),
        new ComboItem(2, "2 — Люминесцентная"),
        new ComboItem(3, "3 — Филаментная"),
        new ComboItem(4, "4 — NonDim"),
        new ComboItem(5, "5 — Park")
    };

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

    public fExecEditor(
        AdlpdsService svc,
        Device? device,
        Guid dbKey,
        IDeviceConfigStore? store,
        DeviceConfigRepository? repository = null,
        bool? isDimmer220 = null)
    {
        Svc = svc;
        Device = device;
        DbKey = dbKey;
        Store = store;
        _repo = repository;
        HasDevice = device != null;
        IsDimmer220 = isDimmer220 ?? LiveDeviceTypes.IsDim220(device?.Name ?? string.Empty);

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

    /// <summary>
    /// Открывает тот же редактор без привязки к онлайн-устройству.
    /// Конфигурация берётся из сохранённой записи группы; чтение/запись по сети отключены.
    /// </summary>
    public fExecEditor(
        AdlpdsService svc,
        DeviceConfigDtoBase source,
        LiveExecConfig initialConfig,
        DeviceConfigRepository? repository = null,
        Func<DeviceConfigDtoBase, LiveExecConfig, Task>? saveAsync = null)
        : this(
            svc,
            null,
            Guid.Empty,
            null,
            repository,
            source is Dimmer220ConfigDto)
    {
        _offlineEditMode = true;
        udBlock.IsEnabled = false;
        _offlineDevice = source ?? throw new ArgumentNullException(nameof(source));
        _offlineInitialConfig = initialConfig ?? throw new ArgumentNullException(nameof(initialConfig));
        _offlineSaveAsync = saveAsync;

        // В автономном редакторе группы MAC задаётся вручную;
        // в редакторе подключённого устройства он читается из устройства.
        tbMac.IsReadOnly = false;
        InputMasks.AttachMac(tbMac);

        Title = $"Редактор исполнительного устройства — {source.Name}";
        bClose.Content = "Сохранить";

        tbSid.Text = source.PkListSid ?? string.Empty;
        tbUuid.Text = source.PkListUuid ?? source.Uuid?.ToString("D") ?? string.Empty;
        tbMac.Text = source.Mac ?? string.Empty;
        tbIp.Text = source.Ip ?? string.Empty;
        tbMask.Text = source.Mask ?? string.Empty;
        tbGateway.Text = source.Gateway ?? string.Empty;

        miSavePreset.IsEnabled = false;
        miLoadPreset.IsEnabled = false;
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
        tabs.Items.Add(new TabItem { Header = "Настройки", Content = BuildSettingsTab() });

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
        InputMasks.AttachSid(tbSid);
        InputMasks.AttachUuid(tbUuid);
        InputMasks.AttachIpv4(tbIp);
        InputMasks.AttachIpv4(tbMask);
        InputMasks.AttachIpv4(tbGateway);
        cbSid.SelectionChanged += (_, _) => SidSelectionChanged();
        btnManageSid.Click += async (_, _) => await ManageSidAsync();
        btnManageUuid.Click += async (_, _) => await ManageUuidAsync();

        miDefault.Click += (_, _) =>
            LoadConfig(LiveConfigDefaults.CreateExecDefault((int)(udBlock.Value ?? 1)));

        miRead.Click += async (_, _) => await ReadAsync();
        miWrite.Click += async (_, _) => await WriteAsync();
        miOpenFile.Click += async (_, _) => await OpenFileAsync();
        miSaveFile.Click += async (_, _) => await SaveFileAsync();
        miLoadPreset.Click += async (_, _) => await LoadPresetAsync();
        miSavePreset.Click += async (_, _) => await SavePresetAsync();

        bClose.Click += async (_, _) => await CloseEditorAsync();

        miRead.IsEnabled = HasDevice;
        miWrite.IsEnabled = HasDevice;
        miLoadPreset.IsEnabled = Store?.GetCurrentPreset(DbKey)?.Exec != null;
    }

    private Control BuildSettingsTab()
    {
        var table = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("220,*"),
            RowSpacing = 10,
            Margin = new Thickness(16)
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

            control.HorizontalAlignment = control is Grid
                ? HorizontalAlignment.Stretch
                : HorizontalAlignment.Left;
            Grid.SetRow(caption, row);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            table.Children.Add(caption);
            table.Children.Add(control);
        }

        if(_repo != null)
            AddRow("SID:", BuildIdentitySelector(cbSid, btnManageSid));
        else
            AddRow("SID (8 hex-символов):", tbSid);

        if(UuidSupported)
            AddRow("UUID:", BuildIdentitySelector(cbUuid, btnManageUuid));
        else
            AddRow("UUID:", tbUuid);
        AddRow("MAC:", tbMac);
        AddRow("IP-адрес:", tbIp);
        AddRow("Маска подсети:", tbMask);
        AddRow("Шлюз:", tbGateway);

        return new ScrollViewer
        {
            Content = table,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
    }

    private static Control BuildIdentitySelector(ComboBox selector, Button manageButton)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };

        Grid.SetColumn(manageButton, 1);
        row.Children.Add(selector);
        row.Children.Add(manageButton);
        return row;
    }

    private void ReadCommonSettings()
    {
        if(!HasDevice || Device == null)
            return;

        tbSid.Text = "";
        tbUuid.Text = "";
        tbMac.Text = "";
        tbIp.Text = "";
        tbMask.Text = "";
        tbGateway.Text = "";

        if(_repo != null)
        {
            _initialSidLoad = LoadSidsAsync(SelectedSid);
            Svc.ReadIdentity(Device, (identity, ok) =>
                Dispatcher.UIThread.Post(async () =>
                {
                    if(_closed || !ok)
                        return;

                    try
                    {
                        await ApplyDeviceIdentityAsync(identity);
                        if(!UuidSupported)
                            tbUuid.Text = identity.Uuid == Guid.Empty
                                ? ""
                                : identity.Uuid.ToString("D").ToUpperInvariant();
                    }
                    catch(Exception ex)
                    {
                        if(!_closed)
                            await Info("Не удалось обработать SID и UUID устройства:\n" +
                                       ex.GetBaseException().Message);
                    }
                }));
        }
        else
        {
            Svc.ReadIdentity(Device, (identity, ok) =>
                Dispatcher.UIThread.Post(() =>
                {
                    if(_closed || !ok)
                        return;

                    tbSid.Text = identity.SystemId.ToString("X8");
                    tbUuid.Text = identity.Uuid == Guid.Empty
                        ? ""
                        : identity.Uuid.ToString("D").ToUpperInvariant();
                }));
        }

        Svc.GetMac(Device, (mac, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(!_closed)
                    tbMac.Text = ok ? mac ?? "" : "";
            }));

        Svc.GetIP(Device, (ip, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(!_closed)
                    tbIp.Text = ok ? ip ?? "" : "";
            }));

        Svc.GetMask(Device, (mask, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(!_closed)
                    tbMask.Text = ok ? mask ?? "" : "";
            }));

        Svc.GetGateway(Device, (gateway, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(!_closed)
                    tbGateway.Text = ok ? gateway ?? "" : "";
            }));
    }

    private string? ConfigTypeOrNull()
    {
        if(_offlineDevice != null)
        {
            try
            {
                return DeviceConfigRepository.ConfigTypeOf(_offlineDevice);
            }
            catch(NotSupportedException)
            {
                return null;
            }
        }

        if(Device == null || string.IsNullOrWhiteSpace(Device.Name))
            return null;

        try
        {
            return DeviceConfigRepository.GetConfigTypeFromDeviceName(Device.Name);
        }
        catch(NotSupportedException)
        {
            return null;
        }
    }

    private async Task ApplyDeviceIdentityAsync(AdlpdsService.DeviceIdentity identity)
    {
        if(_repo == null || Device == null)
            return;

        // Сначала загружаем справочник SID, чтобы не перезаписать выбранное значение.
        await _initialSidLoad;
        if(_closed)
            return;

        string sid = identity.SystemId.ToString("X8");
        string? uuid = identity.Uuid != Guid.Empty
            ? identity.Uuid.ToString("D").ToUpperInvariant()
            : null;
        string? configType = ConfigTypeOrNull();

        bool uuidUsable = UuidSupported && configType != null;
        var knownUuid = uuidUsable && uuid != null
            ? await _repo.FindListUuidAsync(uuid)
            : null;

        if(_closed)
            return;

        // Если UUID уже зарегистрирован, SID берём из его записи в БД.
        if(knownUuid != null)
        {
            string dbSid = knownUuid.FkListSid.Trim();

            if(!string.Equals(sid, dbSid, StringComparison.OrdinalIgnoreCase))
            {
                await Info(
                    $"SystemId устройства ({sid}) не совпадает с SID в БД ({dbSid}) для UUID {uuid}.\n" +
                    $"Выбран SID из БД: {dbSid}.");
            }

            sid = dbSid;
        }

        bool sidExists = await _repo.ListSidExistsAsync(sid);
        bool needSid = !sidExists;
        bool needUuid = uuidUsable && knownUuid == null;
        int deviceTypeId = needUuid
            ? await _repo.GetTaypeDeviceIdAsync(configType!)
            : 0;

        if(_closed)
            return;

        // Повторяем прежний сценарий: отсутствующие идентификаторы предлагаем внести в БД.
        if((needSid || needUuid) && _repo.SupportsListUuid)
        {
            var notes = new List<string>();
            if(uuidUsable && uuid == null)
                notes.Add("UUID не удалось прочитать с устройства, введите его вручную или оставьте пустым.");
            if(!string.IsNullOrWhiteSpace(identity.Note))
                notes.Add(identity.Note);

            var dialog = new fDeviceIdentityDialog(
                $"{Device.Name} {Device.Endpoint?.Address}".Trim(),
                sid, !needSid,
                uuid, !needUuid, uuidUsable,
                "",
                deviceTypeId,
                string.Join("\r\n", notes));

            if(await dialog.ShowDialog<bool>(this))
            {
                await _repo.RegisterDeviceIdentityAsync(
                    dialog.Sid,
                    needUuid ? dialog.Uuid : null,
                    configType ?? "",
                    dialog.SidName,
                    dialog.Sn,
                    dialog.SidComment);

                sid = dialog.Sid;
                sidExists = true;

                if(needUuid)
                    uuid = dialog.Uuid;
            }

            if(_closed)
                return;
        }

        if(!sidExists)
            return;

        _loadingIdentitySelection = true;
        try
        {
            await LoadSidsAsync(sid);
            if(UuidSupported && uuid != null && !_closed)
                await LoadUuidsAsync(uuid);
        }
        finally
        {
            _loadingIdentitySelection = false;
        }
    }

    private async Task LoadSidsAsync(string? selectKey)
    {
        if(_repo == null)
            return;

        try
        {
            var records = await _repo.GetListSidsAsync();
            if(_closed)
                return;

            var items = new List<SidComboItem>
            {
                new() { Key = null, Caption = "— Не назначен —" }
            };

            items.AddRange(records.Select(x => new SidComboItem
            {
                Key = x.PkListSid?.Trim(),
                Caption = $"{x.NameObjSid} ({x.PkListSid?.Trim()})"
            }));

            if(!string.IsNullOrWhiteSpace(selectKey) &&
               !items.Any(x => string.Equals(
                   x.Key, selectKey.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                items.Add(new SidComboItem
                {
                    Key = selectKey.Trim(),
                    Caption = $"Не найден в listSID ({selectKey.Trim()})"
                });
            }

            _loadingIdentitySelection = true;
            cbSid.ItemsSource = items;
            int index = items.FindIndex(x =>
                string.Equals(x.Key, selectKey?.Trim(), StringComparison.OrdinalIgnoreCase));
            cbSid.SelectedIndex = index >= 0 ? index : 0;
        }
        catch(Exception ex)
        {
            if(!_closed)
                await Info("Не удалось загрузить список SID:\n" + ex.GetBaseException().Message);
        }
        finally
        {
            _loadingIdentitySelection = false;
        }
    }

    /// <summary>
    /// Загружает SID/UUID для автономного редактирования устройства из группы.
    /// Если UUID уже зарегистрирован, SID берётся из его записи в listUUID.
    /// </summary>
    private async Task LoadOfflineIdentityAsync()
    {
        if(_repo == null || _offlineDevice == null)
            return;

        try
        {
            string? sid = _offlineDevice.PkListSid?.Trim();
            string? uuid = _offlineDevice.PkListUuid?.Trim();

            if(string.IsNullOrWhiteSpace(uuid) && _offlineDevice.Uuid.HasValue)
                uuid = _offlineDevice.Uuid.Value.ToString("D");

            string? configType = ConfigTypeOrNull();
            if(UuidSupported && !string.IsNullOrWhiteSpace(uuid) && configType != null)
            {
                var registeredUuid = await _repo.FindListUuidAsync(uuid);
                if(registeredUuid != null)
                {
                    int typeId = await _repo.GetTaypeDeviceIdAsync(configType);
                    if(registeredUuid.FkTypeDevices == typeId)
                        sid = registeredUuid.FkListSid.Trim();
                }
            }

            if(_closed)
                return;

            await LoadSidsAsync(sid);
            if(UuidSupported && !_closed)
                await LoadUuidsAsync(uuid);
        }
        catch(Exception ex)
        {
            if(!_closed)
                await Info("Не удалось загрузить идентификаторы SID/UUID:\n" +
                           ex.GetBaseException().Message);
        }
    }

    private void SidSelectionChanged()
    {
        if(!_loadingIdentitySelection && UuidSupported)
            _ = LoadUuidsAsync(SelectedUuid);
    }

    private async Task LoadUuidsAsync(string? selectKey)
    {
        if(_repo == null || !UuidSupported)
            return;

        int version = ++_uuidLoadVersion;
        string? sid = SelectedSid;
        string? type = ConfigTypeOrNull();
        var records = new List<ListUuidEntity>();

        if(!string.IsNullOrEmpty(sid) && type != null)
        {
            try
            {
                records = await _repo.GetListUuidsAsync(sid, type);
            }
            catch(Exception ex)
            {
                if(!_closed && version == _uuidLoadVersion)
                    await Info("Не удалось загрузить список UUID:\n" + ex.GetBaseException().Message);
            }
        }

        if(_closed || version != _uuidLoadVersion)
            return;

        var items = new List<UuidComboItem>
        {
            new() { Key = null, Caption = "— Не выбран —" }
        };
        items.AddRange(records.Select(x => new UuidComboItem
        {
            Key = x.PkListUuid?.Trim(),
            Caption = x.PkListUuid?.Trim() ?? ""
        }));

        _loadingIdentitySelection = true;
        try
        {
            cbUuid.ItemsSource = items;
            int index = items.FindIndex(x =>
                string.Equals(x.Key, selectKey?.Trim(), StringComparison.OrdinalIgnoreCase));
            cbUuid.SelectedIndex = index >= 0 ? index : 0;
        }
        finally
        {
            _loadingIdentitySelection = false;
        }
    }

    private async Task ManageSidAsync()
    {
        if(_repo == null)
            return;

        var form = new ListSidManagerForm(_repo);
        await form.ShowDialog(this);
        await LoadSidsAsync(form.CreatedPkListSid ?? SelectedSid);
        if(UuidSupported)
            await LoadUuidsAsync(SelectedUuid);
    }

    private async Task ManageUuidAsync()
    {
        if(_repo == null)
            return;

        string? sid = SelectedSid;
        if(string.IsNullOrEmpty(sid))
        {
            await Info("Сначала выберите SID.");
            return;
        }

        string? type = ConfigTypeOrNull();
        if(type == null)
        {
            await Info($"Тип устройства «{Device?.Name ?? _offlineDevice?.Name}» не поддерживается.");
            return;
        }

        string caption = (cbSid.SelectedItem as SidComboItem)?.Caption ?? sid;
        var form = new ListUuidManagerForm(_repo, sid, type, caption);
        await form.ShowDialog(this);
        await LoadUuidsAsync(form.CreatedPkListUuid ?? SelectedUuid);
    }

    private async Task<bool> ValidateIdentitySelectionAsync()
    {
        if(!UuidSupported)
            return true;

        if(string.IsNullOrEmpty(SelectedSid))
        {
            await Info("Выберите SID. Кнопка «...» открывает справочник SID.");
            cbSid.Focus();
            return false;
        }

        if(string.IsNullOrEmpty(SelectedUuid))
        {
            await Info("Выберите UUID. Кнопка «...» открывает справочник UUID.");
            cbUuid.Focus();
            return false;
        }

        return true;
    }

    private static bool IsValidIpv4(string? value) =>
        IPAddress.TryParse(value, out var address) &&
        address.AddressFamily == AddressFamily.InterNetwork;

    private static bool IsValidNetmask(string? value)
    {
        if(!IsValidIpv4(value) || !IPAddress.TryParse(value, out var address))
            return false;

        byte[] bytes = address.GetAddressBytes();
        uint mask = (uint)bytes[0] << 24 |
                    (uint)bytes[1] << 16 |
                    (uint)bytes[2] << 8 |
                    bytes[3];

        uint inverted = ~mask;
        return (inverted & (inverted + 1)) == 0;
    }

    private async Task<bool> ValidateCommonSettingsAsync()
    {
        if(!UuidSupported && !string.IsNullOrWhiteSpace(tbSid.Text) &&
           !System.Text.RegularExpressions.Regex.IsMatch(tbSid.Text.Trim(), "^[0-9A-Fa-f]{8}$"))
        {
            await Info("SID должен состоять из 8 шестнадцатеричных символов (0-9, A-F).");
            tbSid.Focus();
            tbSid.SelectAll();
            return false;
        }

        if(!string.IsNullOrWhiteSpace(tbUuid.Text) &&
           !Guid.TryParse(tbUuid.Text.Trim(), out _))
        {
            await Info("Некорректный UUID. Ожидается формат XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX.");
            tbUuid.Focus();
            tbUuid.SelectAll();
            return false;
        }

        if(!await ValidateIdentitySelectionAsync())
            return false;

        bool hasNetworkSettings =
            !string.IsNullOrWhiteSpace(tbIp.Text) ||
            !string.IsNullOrWhiteSpace(tbMask.Text) ||
            !string.IsNullOrWhiteSpace(tbGateway.Text);

        if(hasNetworkSettings && !IsValidIpv4(tbIp.Text))
        {
            await Info("Некорректный IP-адрес. Ожидается формат A.B.C.D.");
            tbIp.Focus();
            tbIp.SelectAll();
            return false;
        }

        if(hasNetworkSettings && !IsValidNetmask(tbMask.Text))
        {
            await Info("Некорректная маска подсети. Единицы должны идти подряд, например 255.255.255.0.");
            tbMask.Focus();
            tbMask.SelectAll();
            return false;
        }

        if(!string.IsNullOrWhiteSpace(tbGateway.Text) && !IsValidIpv4(tbGateway.Text))
        {
            await Info("Некорректный адрес шлюза. Ожидается формат A.B.C.D.");
            tbGateway.Focus();
            tbGateway.SelectAll();
            return false;
        }

        return true;
    }

    private Task Info(string text) => Dialogs.Message(this, text, Title ?? "");

    private void SetChannels(IEnumerable<LiveChannelCfg> items)
    {
        var controlItems = IsDimmer220
            ? new[]
            {
                new StringComboItem("adlp", "DC"),
                new StringComboItem("dmx", "DMX")
            }
            : new[]
            {
                new StringComboItem("adlp", "ADLP"),
                new StringComboItem("dmx", "DMX")
            };

        Channels = new EditableGrid<LiveChannelCfg>(items, createItem: null, allowRemove: false);
        Channels.AddText("№", "Local", readOnly: true)
            .AddText("Глобальный №", "GlobalIndex")
            .AddText("Имя", "Name")
            .AddCombo("Управление", "Control", controlItems)
            .AddCheck("16 бит", "Wide")
            .AddCombo("Протокол", "Protocol", StreamProtocolItems)
            .AddText("Universe", "Universe")
            .AddText("SubNet", "Patch")
            .AddText("Преднакал", "Preheat")
            .AddText("Лимит", "Limit");

        if(IsDimmer220)
            Channels.AddCombo("Кривая", "Curve", DimmerCurveItems);
        else
            Channels.AddText("Кривая", "Curve");

        Channels.AddText("Задержка, мс", "SwitchDelay");
        _channelsHost.Content = Channels;
    }

    private void SetStreams(IEnumerable<LiveStreamCfg> items)
    {
        EditableGrid<LiveStreamCfg>? grid = null;
        // В штатном редакторе DIM220 набор потоков задаётся прошивкой.
        // В группе редактируется автономная конфигурация, поэтому доступны
        // и добавление, и удаление потоков.
        bool canEditStreams = !IsDimmer220 || _offlineEditMode;
        grid = Streams = new EditableGrid<LiveStreamCfg>(
            items,
            canEditStreams
                ? () => new LiveStreamCfg { Index = grid!.Next(x => x.Index), Protocol = "нет" }
                : null,
            allowRemove: canEditStreams);
        grid.AddText("№", "Index")
            .AddCombo("Протокол", "Protocol", StreamProtocolItems)
            .AddText("Вселенная", "Universe")
            .AddText("Адрес", "Address");
        _streamsHost.Content = grid;
    }

    private void OnLoaded()
    {
        int block = HasDevice ? Device!.Block : 1;
        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, block));

        if(_offlineInitialConfig != null)
        {
            LoadConfig(_offlineInitialConfig);
            lStatus.Text = "Загружена конфигурация из группы";
        }
        else
        {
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
        }
        UpdatePresetButton();

        if(_offlineEditMode && _repo != null)
            _initialSidLoad = LoadOfflineIdentityAsync();
        else
            ReadCommonSettings();
    }

    private void UpdateBaseChannel()
    {
        int block = (int)(udBlock.Value ?? 1);
        int baseCh = IsDimmer220
            ? Math.Max(1, _loadedDimmerConfig?.StartChannel ?? 1)
            : _offlineEditMode && Channels != null && Channels.Items.Count > 0
                ? Channels.Items.OrderBy(x => x.Local).First().GlobalIndex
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
            _loadedDimmerConfig = cfg;

        UpdateBaseChannel();
        lStatus.Text = $"Загружено: {Channels.Items.Count} каналов, {Streams.Items.Count} потоков";
    }

    private LiveExecConfig BuildConfig()
    {
        Channels.Commit();
        Streams.Commit();

        var cfg = new LiveExecConfig
        {
            Block = (int)(udBlock.Value ?? 1),
            StartChannel = _offlineEditMode ? _offlineInitialConfig?.StartChannel ?? 0 : 0
        };
        cfg.Channels.AddRange(Channels.Items.Select(CloneChannel));
        cfg.Streams.AddRange(Streams.Items.Select(CloneStream));

        if(IsDimmer220 && _loadedDimmerConfig is { } dimmer)
        {
            cfg.CoreVersion = dimmer.CoreVersion;
            cfg.DeviceName = dimmer.DeviceName;
            cfg.DeviceBlock = dimmer.DeviceBlock;
            cfg.StartChannel = dimmer.StartChannel;
            cfg.ConfigurationState = dimmer.ConfigurationState;
            cfg.FirmwareRequestFlag = dimmer.FirmwareRequestFlag;
            cfg.TargetTemperature = dimmer.TargetTemperature;
            cfg.ArtnetNet2Enabled = dimmer.ArtnetNet2Enabled;
            cfg.ArtnetNet10Enabled = dimmer.ArtnetNet10Enabled;
            cfg.ArtnetNet2Address = dimmer.ArtnetNet2Address;
            cfg.ArtnetNet2Netmask = dimmer.ArtnetNet2Netmask;
            cfg.ArtnetNet10Address = dimmer.ArtnetNet10Address;
            cfg.ArtnetNet10Netmask = dimmer.ArtnetNet10Netmask;
            cfg.StatusTransport = dimmer.StatusTransport;
            cfg.StatusMulticastAddress = dimmer.StatusMulticastAddress;
            cfg.IgmpAddresses = dimmer.IgmpAddresses?.ToList() ?? new();
        }
        return cfg;
    }

    private async Task CloseEditorAsync()
    {
        if(!_offlineEditMode)
        {
            Close();
            return;
        }

        if(_repo != null)
            await _initialSidLoad;

        if(!await ValidateCommonSettingsAsync())
            return;

        if(_offlineDevice != null)
        {
            string? sid = UuidSupported ? SelectedSid : tbSid.Text?.Trim();
            string? uuidText = UuidSupported ? SelectedUuid : tbUuid.Text?.Trim();

            _offlineDevice.PkListSid = string.IsNullOrWhiteSpace(sid) ? null : sid.Trim();
            _offlineDevice.PkListUuid = string.IsNullOrWhiteSpace(uuidText) ? null : uuidText.Trim();
            _offlineDevice.Uuid = Guid.TryParse(uuidText, out var uuid) ? uuid : null;
            _offlineDevice.Mac = tbMac.Text?.Trim() ?? string.Empty;
            _offlineDevice.Ip = tbIp.Text?.Trim() ?? string.Empty;
            _offlineDevice.Mask = tbMask.Text?.Trim() ?? string.Empty;
            _offlineDevice.Gateway = tbGateway.Text?.Trim() ?? string.Empty;
        }

        var resultConfig = BuildConfig();
        ResultConfig = resultConfig;

        if(_offlineSaveAsync != null && _offlineDevice != null)
        {
            try
            {
                await _offlineSaveAsync(_offlineDevice, resultConfig);
            }
            catch(Exception ex)
            {
                ResultConfig = null;
                await Info(
                    "Не удалось сохранить устройство:\n" +
                    ex.GetBaseException().Message +
                    "\n\nОкно редактора оставлено открытым. Исправьте SID/UUID или параметры и повторите сохранение.");
                return;
            }
        }

        Close(true);
    }

    private static void Clamp(NumericUpDown control, int value) =>
        control.Value = Math.Max(control.Minimum, Math.Min(control.Maximum, value));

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
                {
                    LoadConfig(cfg);
                    ReadCommonSettings();
                }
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

        if(!await ValidateCommonSettingsAsync())
            return;

        var cfg = BuildConfig();
        SetBusy(true, $"Запись на устройство {Device!.Endpoint}…");
        bool sent = Svc.WriteExecConfig(Device, cfg, (dev, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(_closed)
                    return;
                if(ok)
                {
                    try
                    {
                        bool commonSettingsSent = false;
                        string? sidToWrite = _repo != null
                            ? SelectedSid
                            : tbSid.Text?.Trim();
                        string? uuidToWrite = UuidSupported
                            ? SelectedUuid
                            : tbUuid.Text?.Trim();

                        if(!string.IsNullOrWhiteSpace(sidToWrite))
                        {
                            Svc.SetSystemId(Device!, sidToWrite.Trim().ToUpperInvariant());
                            commonSettingsSent = true;
                        }

                        if(!string.IsNullOrWhiteSpace(uuidToWrite))
                        {
                            Svc.SetUuid(Device!, uuidToWrite.Trim());
                            commonSettingsSent = true;
                        }

                        if(!string.IsNullOrWhiteSpace(tbIp.Text) &&
                           !string.IsNullOrWhiteSpace(tbMask.Text))
                        {
                            Svc.SetNet(Device!, tbIp.Text.Trim(), tbMask.Text.Trim(), tbGateway.Text!.Trim());
                            commonSettingsSent = true;
                        }

                        SetBusy(false, commonSettingsSent
                            ? "Конфигурация записана; общие настройки отправлены"
                            : "Конфигурация записана");
                    }
                    catch(Exception ex)
                    {
                        SetBusy(false, "Конфигурация записана, но общие настройки не отправлены");
                        _ = Info("Не удалось отправить общие настройки:\n" + ex.GetBaseException().Message);
                    }
                }
                else
                {
                    SetBusy(false, "Не удалось записать конфигурацию (таймаут).");
                }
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
