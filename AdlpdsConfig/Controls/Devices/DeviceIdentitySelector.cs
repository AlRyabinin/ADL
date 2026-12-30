using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using AdlpLib.Configuration.Application;
using AdlpLib.Models.Devices;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>
/// Встроенный выбор SID и UUID для редакторов устройств.
/// Открывает существующие менеджеры справочников, но не создаёт отдельное окно выбора идентификаторов.
/// </summary>
public sealed class DeviceIdentitySelector
{
    private sealed class SidItem
    {
        public string? Key { get; init; }
        public string Caption { get; init; } = string.Empty;
        public override string ToString() => Caption;
    }

    private sealed class UuidItem
    {
        public string? Key { get; init; }
        public string Caption { get; init; } = string.Empty;
        public override string ToString() => Caption;
    }

    private readonly DeviceConfigDtoBase _device;
    private readonly DeviceConfigRepository _repository;
    private readonly string _configType;
    private readonly ComboBox _sid = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _uuid = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _manageSid = new() { Content = "Управление SID…", MinWidth = 135 };
    private readonly Button _manageUuid = new() { Content = "Управление UUID…", MinWidth = 135 };
    private readonly TextBlock _status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private Window? _owner;
    private bool _loading;
    private int _uuidLoadVersion;

    private string? SelectedSid => (_sid.SelectedItem as SidItem)?.Key?.Trim();
    private string? SelectedUuid => (_uuid.SelectedItem as UuidItem)?.Key?.Trim();

    /// <summary>Визуальный элемент с двумя селекторами и кнопками менеджеров.</summary>
    public Control View { get; }

    /// <summary>
    /// Создаёт встроенный редактор идентификаторов для конкретного типа устройства.
    /// </summary>
    public DeviceIdentitySelector(
        DeviceConfigDtoBase device,
        DeviceConfigRepository repository)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _configType = DeviceConfigRepository.ConfigTypeOf(device);

        View = BuildView();

        _sid.SelectionChanged += async (_, _) =>
        {
            if(!_loading)
                await LoadUuidsAsync(SelectedUuid);
        };
        _manageSid.Click += async (_, _) => await ManageSidAsync();
        _manageUuid.Click += async (_, _) => await ManageUuidAsync();
    }

    /// <summary>
    /// Загружает справочники и восстанавливает SID/UUID текущего устройства.
    /// </summary>
    public async Task LoadAsync(Window owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        try
        {
            SetBusy(true, "Загрузка справочников SID/UUID…");

            string? sid = _device.PkListSid?.Trim();
            string? uuid = _device.PkListUuid?.Trim();

            if(string.IsNullOrWhiteSpace(uuid) && _device.Uuid.HasValue)
                uuid = _device.Uuid.Value.ToString("D");

            // Для зарегистрированного UUID SID всегда берём из самой записи UUID.
            if(!string.IsNullOrWhiteSpace(uuid))
            {
                var registeredUuid = await _repository.FindListUuidAsync(uuid);
                if(registeredUuid != null)
                {
                    int typeId = await _repository.GetTaypeDeviceIdAsync(_configType);
                    if(registeredUuid.FkTypeDevices == typeId)
                        sid = registeredUuid.FkListSid.Trim();
                }
            }

            var records = await _repository.GetListSidsAsync();
            var items = new List<SidItem>
            {
                new() { Key = null, Caption = "— Выберите SID —" }
            };
            items.AddRange(records.Select(record => new SidItem
            {
                Key = record.PkListSid?.Trim(),
                Caption = $"{record.NameObjSid} ({record.PkListSid?.Trim()})"
            }));

            AddMissingSid(items, sid);

            _loading = true;
            _sid.ItemsSource = items;
            int index = items.FindIndex(item =>
                string.Equals(item.Key, sid, StringComparison.OrdinalIgnoreCase));
            _sid.SelectedIndex = index >= 0 ? index : 0;
            _loading = false;

            await LoadUuidsAsync(uuid);
            SetBusy(false, "Выберите SID и UUID устройства.");
        }
        catch(Exception ex)
        {
            _loading = false;
            SetBusy(false, "Не удалось загрузить справочники SID/UUID.");
            await Dialogs.Message(
                owner,
                "Не удалось загрузить справочники SID/UUID:\r\n" + ex.GetBaseException().Message,
                "Ошибка");
        }
    }

    /// <summary>
    /// Проверяет выбранную пару и записывает её в DTO перед сохранением.
    /// </summary>
    public async Task<bool> ApplySelectionAsync(Window owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        string? sid = SelectedSid;
        if(string.IsNullOrWhiteSpace(sid))
        {
            await Dialogs.Message(owner, "Выберите SID устройства.", "Проверка данных");
            _sid.Focus();
            return false;
        }

        string? uuid = SelectedUuid;
        if(string.IsNullOrWhiteSpace(uuid))
        {
            await Dialogs.Message(owner, "Выберите UUID устройства.", "Проверка данных");
            _uuid.Focus();
            return false;
        }

        try
        {
            SetBusy(true, "Проверка выбранных SID/UUID…");

            var records = await _repository.GetListUuidsAsync(sid, _configType);
            if(!records.Any(record =>
                   string.Equals(record.PkListUuid?.Trim(), uuid, StringComparison.OrdinalIgnoreCase)))
            {
                SetBusy(false, "UUID не относится к выбранным SID и типу устройства.");
                await Dialogs.Message(
                    owner,
                    "Выбранный UUID отсутствует в listUUID для указанного SID и типа устройства. " +
                    "Выберите другой UUID или создайте его через «Управление UUID…».",
                    "Ошибка проверки");
                _uuid.Focus();
                return false;
            }

            _device.PkListSid = sid.Trim();
            _device.PkListUuid = uuid.Trim();
            _device.Uuid = Guid.TryParse(uuid, out var parsedUuid) ? parsedUuid : null;

            SetBusy(false, "SID и UUID проверены.");
            return true;
        }
        catch(Exception ex)
        {
            SetBusy(false, "Не удалось проверить SID/UUID.");
            await Dialogs.Message(
                owner,
                "Ошибка проверки SID/UUID:\r\n" + ex.GetBaseException().Message,
                "Ошибка");
            return false;
        }
    }

    private Control BuildView()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("100,*,Auto"),
            RowDefinitions = new RowDefinitions
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8,
            RowSpacing = 8
        };

        var sidLabel = new TextBlock
        {
            Text = "SID:",
            VerticalAlignment = VerticalAlignment.Center
        };
        var uuidLabel = new TextBlock
        {
            Text = "UUID:",
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid.SetRow(sidLabel, 0);
        Grid.SetRow(_sid, 0);
        Grid.SetColumn(_sid, 1);
        Grid.SetRow(_manageSid, 0);
        Grid.SetColumn(_manageSid, 2);

        Grid.SetRow(uuidLabel, 1);
        Grid.SetColumn(uuidLabel, 0);
        Grid.SetRow(_uuid, 1);
        Grid.SetColumn(_uuid, 1);
        Grid.SetRow(_manageUuid, 1);
        Grid.SetColumn(_manageUuid, 2);

        Grid.SetRow(_status, 2);
        Grid.SetColumn(_status, 1);
        Grid.SetColumnSpan(_status, 2);

        grid.Children.Add(sidLabel);
        grid.Children.Add(_sid);
        grid.Children.Add(_manageSid);
        grid.Children.Add(uuidLabel);
        grid.Children.Add(_uuid);
        grid.Children.Add(_manageUuid);
        grid.Children.Add(_status);

        return grid;
    }

    private static void AddMissingSid(List<SidItem> items, string? sid)
    {
        if(string.IsNullOrWhiteSpace(sid) ||
           items.Any(item => string.Equals(item.Key, sid.Trim(), StringComparison.OrdinalIgnoreCase)))
            return;

        items.Add(new SidItem
        {
            Key = sid.Trim(),
            Caption = $"Не найден в listSID ({sid.Trim()})"
        });
    }

    private async Task LoadUuidsAsync(string? selectedUuid)
    {
        int version = ++_uuidLoadVersion;
        string? sid = SelectedSid;
        var records = new List<ListUuidEntity>();

        if(!string.IsNullOrWhiteSpace(sid))
        {
            try
            {
                records = await _repository.GetListUuidsAsync(sid, _configType);
            }
            catch(Exception ex)
            {
                var owner = _owner;
                if(version == _uuidLoadVersion && owner != null)
                    await Dialogs.Message(
                        owner,
                        "Не удалось загрузить список UUID:\r\n" + ex.GetBaseException().Message,
                        "Ошибка");
            }
        }

        if(version != _uuidLoadVersion)
            return;

        var items = new List<UuidItem>
        {
            new() { Key = null, Caption = "— Выберите UUID —" }
        };
        items.AddRange(records.Select(record => new UuidItem
        {
            Key = record.PkListUuid?.Trim(),
            Caption = $"{record.PkListUuid?.Trim()}  (блок {record.NumBlock}, SN {record.Sn})"
        }));

        if(!string.IsNullOrWhiteSpace(selectedUuid) &&
           !items.Any(item => string.Equals(
               item.Key, selectedUuid.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            items.Add(new UuidItem
            {
                Key = selectedUuid.Trim(),
                Caption = $"Не найден для выбранного SID ({selectedUuid.Trim()})"
            });
        }

        _loading = true;
        _uuid.ItemsSource = items;
        int index = items.FindIndex(item =>
            string.Equals(item.Key, selectedUuid?.Trim(), StringComparison.OrdinalIgnoreCase));
        _uuid.SelectedIndex = index >= 0 ? index : 0;
        _loading = false;

        _manageUuid.IsEnabled = !string.IsNullOrWhiteSpace(sid);
    }

    private async Task ManageSidAsync()
    {
        var owner = _owner;
        if(owner == null)
            return;

        var form = new ListSidManagerForm(_repository);
        await form.ShowDialog(owner);
        await ReloadAfterManagerAsync(form.CreatedPkListSid ?? SelectedSid, SelectedUuid);
    }

    private async Task ManageUuidAsync()
    {
        var owner = _owner;
        if(owner == null)
            return;

        string? sid = SelectedSid;
        if(string.IsNullOrWhiteSpace(sid))
        {
            await Dialogs.Message(owner, "Сначала выберите SID.", "Проверка данных");
            _sid.Focus();
            return;
        }

        string caption = (_sid.SelectedItem as SidItem)?.Caption ?? sid;
        var form = new ListUuidManagerForm(_repository, sid, _configType, caption);
        await form.ShowDialog(owner);
        await LoadUuidsAsync(form.CreatedPkListUuid ?? SelectedUuid);
    }

    private async Task ReloadAfterManagerAsync(string? selectedSid, string? selectedUuid)
    {
        try
        {
            var records = await _repository.GetListSidsAsync();
            var items = new List<SidItem>
            {
                new() { Key = null, Caption = "— Выберите SID —" }
            };
            items.AddRange(records.Select(record => new SidItem
            {
                Key = record.PkListSid?.Trim(),
                Caption = $"{record.NameObjSid} ({record.PkListSid?.Trim()})"
            }));
            AddMissingSid(items, selectedSid);

            _loading = true;
            _sid.ItemsSource = items;
            int index = items.FindIndex(item =>
                string.Equals(item.Key, selectedSid?.Trim(), StringComparison.OrdinalIgnoreCase));
            _sid.SelectedIndex = index >= 0 ? index : 0;
            _loading = false;

            await LoadUuidsAsync(selectedUuid);
        }
        catch(Exception ex)
        {
            _loading = false;
            var owner = _owner;
            if(owner != null)
                await Dialogs.Message(
                    owner,
                    "Не удалось обновить справочник SID:\r\n" + ex.GetBaseException().Message,
                    "Ошибка");
        }
    }

    private void SetBusy(bool busy, string status)
    {
        _status.Text = status;
        _sid.IsEnabled = !busy;
        _uuid.IsEnabled = !busy;
        _manageSid.IsEnabled = !busy;
        _manageUuid.IsEnabled = !busy && !string.IsNullOrWhiteSpace(SelectedSid);
    }
}
