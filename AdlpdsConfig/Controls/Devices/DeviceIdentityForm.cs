using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using AdlpLib.Configuration.Application;
using AdlpLib.Models.Devices;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>
/// Назначение SID и UUID из справочников listSID/listUUID перед сохранением
/// устройства в БД. Ошибка сохранения не закрывает окно и не сбрасывает выбор.
/// </summary>
public sealed class DeviceIdentityForm : Window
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

    private readonly ComboBox _cbSid = new() { MinWidth = 420, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _cbUuid = new() { MinWidth = 420, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _manageSid = new() { Content = "Управление SID…", MinWidth = 135 };
    private readonly Button _manageUuid = new() { Content = "Управление UUID…", MinWidth = 135 };
    private readonly Button _save = new() { Content = "Сохранить", MinWidth = 110, IsDefault = true };
    private readonly Button _cancel = new() { Content = "Отмена", MinWidth = 110, IsCancel = true };
    private readonly TextBlock _status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private bool _loadingSelection;
    private int _uuidLoadVersion;

    private string? SelectedSid => (_cbSid.SelectedItem as SidItem)?.Key?.Trim();
    private string? SelectedUuid => (_cbUuid.SelectedItem as UuidItem)?.Key?.Trim();

    public DeviceIdentityForm(DeviceConfigDtoBase device, DeviceConfigRepository repository)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _configType = DeviceConfigRepository.ConfigTypeOf(device);

        Title = $"Идентификаторы устройства — {device.Name}";
        Width = 720;
        Height = 270;
        MinWidth = 620;
        MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        BuildLayout();

        _cbSid.SelectionChanged += async (_, _) =>
        {
            if(!_loadingSelection)
                await LoadUuidsAsync(null);
        };
        _manageSid.Click += async (_, _) => await ManageSidAsync();
        _manageUuid.Click += async (_, _) => await ManageUuidAsync();
        _save.Click += async (_, _) => await SaveAsync();
        _cancel.Click += (_, _) => Close(false);

        Opened += async (_, _) => await LoadSidsAsync(_device.PkListSid, _device.PkListUuid);
    }

    private void BuildLayout()
    {
        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("110,*,Auto"),
            RowDefinitions = new RowDefinitions
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8,
            RowSpacing = 12,
            Margin = new Thickness(16)
        };

        var sidLabel = new TextBlock { Text = "SID:", VerticalAlignment = VerticalAlignment.Center };
        var uuidLabel = new TextBlock { Text = "UUID:", VerticalAlignment = VerticalAlignment.Center };

        Grid.SetRow(sidLabel, 0);
        Grid.SetRow(_cbSid, 0);
        Grid.SetColumn(_cbSid, 1);
        Grid.SetRow(_manageSid, 0);
        Grid.SetColumn(_manageSid, 2);

        Grid.SetRow(uuidLabel, 1);
        Grid.SetColumn(uuidLabel, 0);
        Grid.SetRow(_cbUuid, 1);
        Grid.SetColumn(_cbUuid, 1);
        Grid.SetRow(_manageUuid, 1);
        Grid.SetColumn(_manageUuid, 2);

        fields.Children.Add(sidLabel);
        fields.Children.Add(_cbSid);
        fields.Children.Add(_manageSid);
        fields.Children.Add(uuidLabel);
        fields.Children.Add(_cbUuid);
        fields.Children.Add(_manageUuid);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        buttons.Children.Add(_save);
        buttons.Children.Add(_cancel);

        var bottom = new DockPanel { Margin = new Thickness(16, 0, 16, 16) };
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.Add(buttons);
        bottom.Children.Add(_status);

        var root = new DockPanel();
        DockPanel.SetDock(fields, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(fields);
        root.Children.Add(bottom);
        Content = root;
    }

    private async Task LoadSidsAsync(string? selectedSid, string? selectedUuid)
    {
        try
        {
            SetBusy(true, "Загрузка справочников SID/UUID…");

            // Если UUID уже зарегистрирован, его SID является главным источником связи.
            // Это повторяет поведение обычного редактора и исправляет устаревший/пустой SID.
            if(!string.IsNullOrWhiteSpace(selectedUuid))
            {
                var registeredUuid = await _repository.FindListUuidAsync(selectedUuid.Trim());
                if(registeredUuid != null)
                {
                    int typeId = await _repository.GetTaypeDeviceIdAsync(_configType);
                    if(registeredUuid.FkTypeDevices == typeId)
                    {
                        string uuidSid = registeredUuid.FkListSid.Trim();
                        if(!string.Equals(selectedSid, uuidSid, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedSid = uuidSid;
                            _status.Text = $"SID выбран из зарегистрированной записи UUID: {uuidSid}.";
                        }
                    }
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

            if(!string.IsNullOrWhiteSpace(selectedSid) &&
               !items.Any(item => string.Equals(item.Key, selectedSid.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                items.Add(new SidItem
                {
                    Key = selectedSid.Trim(),
                    Caption = $"Не найден в listSID ({selectedSid.Trim()})"
                });
            }

            _loadingSelection = true;
            _cbSid.ItemsSource = items;
            int index = items.FindIndex(item =>
                string.Equals(item.Key, selectedSid?.Trim(), StringComparison.OrdinalIgnoreCase));
            _cbSid.SelectedIndex = index >= 0 ? index : 0;
            _loadingSelection = false;

            await LoadUuidsAsync(selectedUuid);
            SetBusy(false, "Выберите SID и соответствующий UUID.");
        }
        catch(Exception ex)
        {
            _loadingSelection = false;
            SetBusy(false, "Не удалось загрузить справочники.");
            await Dialogs.Message(this,
                "Не удалось загрузить список SID:\r\n" + ex.GetBaseException().Message,
                "Ошибка");
        }
    }

    private async Task LoadUuidsAsync(string? selectedUuid)
    {
        int version = ++_uuidLoadVersion;
        string? sid = SelectedSid;

        List<ListUuidEntity> records = new();
        if(!string.IsNullOrWhiteSpace(sid))
        {
            try
            {
                records = await _repository.GetListUuidsAsync(sid, _configType);
            }
            catch(Exception ex)
            {
                if(version == _uuidLoadVersion)
                    await Dialogs.Message(this,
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
           !items.Any(item => string.Equals(item.Key, selectedUuid.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            items.Add(new UuidItem
            {
                Key = selectedUuid.Trim(),
                Caption = $"Не найден для выбранного SID ({selectedUuid.Trim()})"
            });
        }

        _loadingSelection = true;
        _cbUuid.ItemsSource = items;
        int index = items.FindIndex(item =>
            string.Equals(item.Key, selectedUuid?.Trim(), StringComparison.OrdinalIgnoreCase));
        _cbUuid.SelectedIndex = index >= 0 ? index : 0;
        _loadingSelection = false;

        _manageUuid.IsEnabled = !string.IsNullOrWhiteSpace(sid);
    }

    private async Task ManageSidAsync()
    {
        var form = new ListSidManagerForm(_repository);
        await form.ShowDialog(this);
        await LoadSidsAsync(form.CreatedPkListSid ?? SelectedSid, SelectedUuid);
    }

    private async Task ManageUuidAsync()
    {
        string? sid = SelectedSid;
        if(string.IsNullOrWhiteSpace(sid))
        {
            await Dialogs.Message(this, "Сначала выберите SID.", "Проверка данных");
            _cbSid.Focus();
            return;
        }

        string caption = (_cbSid.SelectedItem as SidItem)?.Caption ?? sid;
        var form = new ListUuidManagerForm(_repository, sid, _configType, caption);
        await form.ShowDialog(this);
        await LoadUuidsAsync(form.CreatedPkListUuid ?? SelectedUuid);
    }

    private async Task SaveAsync()
    {
        string? sid = SelectedSid;
        if(string.IsNullOrWhiteSpace(sid))
        {
            await Dialogs.Message(this, "Выберите SID устройства.", "Проверка данных");
            _cbSid.Focus();
            return;
        }

        string? uuid = SelectedUuid;
        if(string.IsNullOrWhiteSpace(uuid))
        {
            await Dialogs.Message(this, "Выберите UUID устройства.", "Проверка данных");
            _cbUuid.Focus();
            return;
        }

        try
        {
            SetBusy(true, "Проверка SID/UUID и сохранение устройства…");

            // Перечитываем список перед сохранением: UUID должен по-прежнему
            // принадлежать выбранному SID и типу устройства.
            var uuids = await _repository.GetListUuidsAsync(sid, _configType);
            if(!uuids.Any(record =>
                   string.Equals(record.PkListUuid?.Trim(), uuid, StringComparison.OrdinalIgnoreCase)))
            {
                SetBusy(false, "Выбранный UUID не относится к этому SID или типу устройства.");
                await Dialogs.Message(this,
                    "Выбранный UUID отсутствует в listUUID для указанного SID и типа устройства. " +
                    "Выберите другой UUID или создайте новый через «Управление UUID…».",
                    "Ошибка проверки");
                _cbUuid.Focus();
                return;
            }

            _device.PkListSid = sid;
            _device.PkListUuid = uuid;
            _device.Uuid = Guid.TryParse(uuid, out var parsedUuid) ? parsedUuid : null;

            long id = await _repository.SaveAsync(_device);
            _device.Id = id;

            SetBusy(false, "Устройство сохранено.");
            Close(true);
        }
        catch(Exception ex)
        {
            SetBusy(false, "Сохранение не выполнено. Исправьте данные и повторите.");
            await Dialogs.Message(this,
                "Не удалось сохранить устройство:\r\n" + ex.GetBaseException().Message +
                "\r\n\r\nОкно оставлено открытым. Вы можете изменить SID/UUID и повторить сохранение.",
                "Ошибка сохранения");
            _cbUuid.Focus();
        }
    }

    private void SetBusy(bool busy, string status)
    {
        _status.Text = status;
        _cbSid.IsEnabled = !busy;
        _cbUuid.IsEnabled = !busy;
        _manageSid.IsEnabled = !busy;
        _manageUuid.IsEnabled = !busy && !string.IsNullOrWhiteSpace(SelectedSid);
        _save.IsEnabled = !busy;
        _cancel.IsEnabled = !busy;
    }
}
