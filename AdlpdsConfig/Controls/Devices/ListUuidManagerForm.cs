using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>
/// Управление записями listUUID для выбранного SID и типа устройства.
/// Пользователь вводит SN, PKlistUUID генерируется триггером MySQL.
/// </summary>
public sealed class ListUuidManagerForm : Window
{
    private readonly DeviceConfigRepository _repository;
    private readonly string _sid;
    private readonly string _configType;

    private readonly TextBlock _lblContext = new() { Margin = new Thickness(12, 12, 12, 0) };
    private readonly DataGrid _gridUuids = new();
    private readonly TextBox _txtSn = new() { Width = 320, HorizontalAlignment = HorizontalAlignment.Left, Watermark = "SN :091-0191-006910" };
    private readonly Button _btnCreate = new() { Content = "Создать UUID", MinWidth = 120 };
    private readonly Button _btnRefresh = new() { Content = "Обновить", MinWidth = 100 };
    private readonly Button _btnClose = new() { Content = "Закрыть", MinWidth = 100 };
    private readonly TextBlock _lblCount = new() { Text = "Записей: 0", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _lblStatus = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.DimGray };

    private bool _loading;

    /// <summary>Ключ последней созданной записи. Выбирается в списке после закрытия формы.</summary>
    public string? CreatedPkListUuid { get; private set; }

    public ListUuidManagerForm(DeviceConfigRepository repository, string sid, string configType, string? sidCaption = null)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _sid = sid?.Trim() ?? throw new ArgumentNullException(nameof(sid));
        _configType = configType ?? throw new ArgumentNullException(nameof(configType));

        Title = "Справочник UUID";
        Width = 1000;
        Height = 560;
        MinWidth = 820;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _lblContext.Text = $"SID: {sidCaption ?? _sid}     Тип устройства: {_configType}";

        BuildLayout();
        InputMasks.AttachSerialNumber(_txtSn);
        Opened += async (_, _) => await ReloadAsync();
    }

    private void BuildLayout()
    {
        _gridUuids.IsReadOnly = true;
        _gridUuids.AutoGenerateColumns = false;
        _gridUuids.SelectionMode = DataGridSelectionMode.Single;
        _gridUuids.GridLinesVisibility = DataGridGridLinesVisibility.All;
        _gridUuids.Margin = new Thickness(12, 6);
        void Col(string header, string path, double width = 0) => _gridUuids.Columns.Add(new DataGridTextColumn
        {
            Header = header,
            Binding = new Binding(path),
            Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        Col("UUID", nameof(ListUuidEntity.PkListUuid), 280);
        Col("SN", nameof(ListUuidEntity.Sn), 200);
        Col("№", nameof(ListUuidEntity.NumBlock), 70);
        Col("Создал", nameof(ListUuidEntity.RegWebUser), 150);
        Col("Дата создания", nameof(ListUuidEntity.DateRec));

        var form = new StackPanel { Spacing = 8 };
        form.Children.Add(new TextBlock { Text = "Создать UUID", FontWeight = FontWeight.SemiBold });
        form.Children.Add(new TextBlock { Text = "Серийный номер (SN), формат SN :NNN-NNNN-NNNNNN" });
        form.Children.Add(_txtSn);
        form.Children.Add(_btnCreate);
        var group = new Border
        {
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(12),
            Margin = new Thickness(12, 6),
            Child = form
        };

        var bottom = new DockPanel { Margin = new Thickness(12, 6, 12, 12) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        right.Children.Add(_btnRefresh);
        right.Children.Add(_btnClose);
        DockPanel.SetDock(right, Dock.Right);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        left.Children.Add(_lblCount);
        left.Children.Add(_lblStatus);
        bottom.Children.Add(right);
        bottom.Children.Add(left);

        var root = new DockPanel();
        DockPanel.SetDock(_lblContext, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(group, Dock.Bottom);
        root.Children.Add(_lblContext);
        root.Children.Add(bottom);
        root.Children.Add(group);
        root.Children.Add(_gridUuids);
        Content = root;

        _btnCreate.Click += async (_, _) => await CreateAsync();
        _btnRefresh.Click += async (_, _) => await ReloadAsync(CreatedPkListUuid);
        _btnClose.Click += (_, _) => Close(true);
    }

    private void SetBusy(bool busy)
    {
        Cursor = busy ? new Cursor(StandardCursorType.Wait) : null;
        _btnRefresh.IsEnabled = !busy;
        _btnCreate.IsEnabled = !busy;
    }

    private async Task ReloadAsync(string? selectKey = null)
    {
        try
        {
            _loading = true;
            SetBusy(true);

            var records = await _repository.GetListUuidsAsync(_sid, _configType);
            _gridUuids.ItemsSource = records;

            if(!string.IsNullOrWhiteSpace(selectKey))
            {
                var item = records.FirstOrDefault(x =>
                    string.Equals(x.PkListUuid?.Trim(), selectKey.Trim(), StringComparison.OrdinalIgnoreCase));
                if(item != null)
                {
                    _gridUuids.SelectedItem = item;
                    _gridUuids.ScrollIntoView(item, null);
                }
            }

            _lblCount.Text = $"Записей: {records.Count}";
            _lblStatus.Text = "Справочник загружен.";
        }
        catch(Exception ex)
        {
            _lblStatus.Text = "Не удалось загрузить справочник.";
            await Dialogs.Message(this, "Не удалось загрузить список UUID:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            _loading = false;
            SetBusy(false);
        }
    }

    /// <summary>
    /// Нормализует введённый SN к виду «SN :NNN-NNNN-NNNNNN». Принимает как полный формат,
    /// так и просто 13 цифр (замена MaskedTextBox из WinForms).
    /// </summary>
    private static bool TryNormalizeSn(string? text, out string sn)
    {
        sn = "";
        string digits = Regex.Replace(text ?? "", @"\D", "");
        if(digits.Length != 13)
            return false;

        sn = $"SN :{digits[..3]}-{digits.Substring(3, 4)}-{digits.Substring(7, 6)}";
        return true;
    }

    private async Task CreateAsync()
    {
        if(_loading)
            return;

        if(!TryNormalizeSn(_txtSn.Text, out string sn))
        {
            await Dialogs.Message(this, "Введите SN полностью: SN :NNN-NNNN-NNNNNN", "Проверка данных");
            _txtSn.Focus();
            return;
        }

        try
        {
            SetBusy(true);
            _lblStatus.Text = "Создание записи…";

            var created = await _repository.CreateListUuidAsync(_sid, _configType, sn);
            CreatedPkListUuid = created.PkListUuid?.Trim();

            _txtSn.Text = "";

            await ReloadAsync(CreatedPkListUuid);
            _lblStatus.Text = $"Создан UUID: {CreatedPkListUuid}";
            _txtSn.Focus();
        }
        catch(Exception ex)
        {
            _lblStatus.Text = "Ошибка создания UUID.";
            await Dialogs.Message(this, "Не удалось создать запись UUID:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }
}
