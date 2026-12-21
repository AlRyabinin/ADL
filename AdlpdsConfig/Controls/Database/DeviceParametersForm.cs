using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;
using Avalonia;
using Avalonia.Input;

namespace AdlpdsConfig.Controls.Database;

/// <summary>
/// Окно редактирования справочника параметров устройств.
/// </summary>
public sealed class DeviceParametersForm : Window
{
    private readonly DeviceConfigRepository _repo;
    private readonly ObservableCollection<DeviceParameterEntity> _items = new();
    private bool _isBusy;

    private readonly DataGrid _grid = new();
    private readonly Button _addButton = new() { Content = "Добавить", MinWidth = 110 };
    private readonly Button _deleteButton = new() { Content = "Удалить", MinWidth = 110 };
    private readonly Button _saveButton = new() { Content = "Сохранить", MinWidth = 110 };
    private readonly Button _refreshButton = new() { Content = "Обновить", MinWidth = 110 };
    private readonly Button _closeButton = new() { Content = "Закрыть", MinWidth = 110 };
    private readonly TextBlock _status = new()
    {
        Text = "Записей: 0",
        VerticalAlignment = VerticalAlignment.Center,
        Foreground = Brushes.DimGray
    };

    /// <summary>Создаёт окно справочника параметров устройств.</summary>
    public DeviceParametersForm(DeviceConfigRepository repo)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));

        Title = "Параметры устройств";
        Width = 1250;
        Height = 650;
        MinWidth = 900;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        BuildUi();
        Opened += async (_, _) => await LoadDataAsync();
    }

    private void BuildUi()
    {
        _grid.AutoGenerateColumns = false;
        _grid.IsReadOnly = false;
        _grid.SelectionMode = DataGridSelectionMode.Single;
        _grid.GridLinesVisibility = DataGridGridLinesVisibility.All;
        _grid.HeadersVisibility = DataGridHeadersVisibility.Column;
        _grid.CanUserResizeColumns = true;
        _grid.CanUserReorderColumns = true;
        _grid.CanUserSortColumns = true;
        _grid.Margin = new Thickness(8, 0);
        _grid.ItemsSource = _items;
        _grid.SelectionChanged += (_, _) => UpdateButtons();

        AddTextColumn("Индекс", nameof(DeviceParameterEntity.Index), 0.55);
        AddTextColumn("Тип устройства", nameof(DeviceParameterEntity.DeviceType), 1.2);
        AddTextColumn("Код устройства", nameof(DeviceParameterEntity.DeviceCode), 0.9);
        AddTextColumn("Объект", nameof(DeviceParameterEntity.ObjectType), 0.95);
        AddAccessColumn("GET", nameof(DeviceParameterEntity.CanGet));
        AddAccessColumn("SET", nameof(DeviceParameterEntity.CanSet));
        AddTextColumn("Тип данных", nameof(DeviceParameterEntity.DataType), 0.75);
        AddTextColumn("Название в JSON", nameof(DeviceParameterEntity.JsonName), 1.2);
        AddTextColumn("Название", nameof(DeviceParameterEntity.Name), 1.2);
        AddTextColumn("Описание", nameof(DeviceParameterEntity.Description), 2.2);

        var toolbar = new WrapPanel { Margin = new Thickness(8, 8, 8, 6) };
        foreach(var button in new[] { _addButton, _deleteButton, _saveButton, _refreshButton })
        {
            button.Margin = new Thickness(3, 2);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            toolbar.Children.Add(button);
        }

        _addButton.Click += (_, _) => AddRow();
        _deleteButton.Click += (_, _) => DeleteSelectedRow();
        _saveButton.Click += async (_, _) => await SaveDataAsync();
        _refreshButton.Click += async (_, _) => await LoadDataAsync();
        _closeButton.Click += (_, _) => Close();

        var bottom = new DockPanel { Margin = new Thickness(12, 8) };
        DockPanel.SetDock(_closeButton, Dock.Right);
        _closeButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        bottom.Children.Add(_closeButton);
        bottom.Children.Add(_status);

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(toolbar);
        root.Children.Add(bottom);
        root.Children.Add(_grid);
        Content = root;

        UpdateButtons();
    }

    private void AddTextColumn(string header, string property, double width)
    {
        _grid.Columns.Add(new DataGridTextColumn
        {
            Header = header,
            Binding = new Binding(property) { Mode = BindingMode.TwoWay },
            Width = new DataGridLength(width, DataGridLengthUnitType.Star)
        });
    }

    private void AddAccessColumn(string header, string property)
    {
        _grid.Columns.Add(new DataGridCheckBoxColumn
        {
            Header = header,
            Binding = new Binding(property) { Mode = BindingMode.TwoWay },
            IsThreeState = true,
            Width = new DataGridLength(0.55, DataGridLengthUnitType.Star)
        });
    }

    private void AddRow()
    {
        var row = new DeviceParameterEntity
        {
            Index = 0,
            DeviceType = "",
            DeviceCode = "",
            ObjectType = "DEVICE",
            CanGet = null,
            CanSet = null,
            DataType = "U8",
            JsonName = "",
            Name = "",
            Description = ""
        };

        _items.Add(row);
        _grid.SelectedItem = row;
        UpdateButtons();
        _status.Text = "Добавлена новая строка. Заполните поля и нажмите «Сохранить».";
    }

    private void DeleteSelectedRow()
    {
        if(_grid.SelectedItem is not DeviceParameterEntity selected)
            return;

        _items.Remove(selected);
        UpdateButtons();
        _status.Text = "Строка удалена из списка. Нажмите «Сохранить», чтобы применить удаление в БД.";
    }

    private async Task LoadDataAsync()
    {
        SetBusy(true, "Загрузка справочника…");
        try
        {
            var rows = await _repo.GetDeviceParametersAsync();
            _items.Clear();
            foreach(var row in rows)
                _items.Add(row);

            _status.Foreground = Brushes.DimGray;
            _status.Text = $"Записей: {_items.Count}";
        }
        catch(Exception ex)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = "Ошибка загрузки";
            await Dialogs.Message(this, $"Не удалось загрузить параметры устройств:\n{ex.GetBaseException().Message}", "Ошибка");
        }
        finally
        {
            SetBusy(false, _status.Text);
            UpdateButtons();
        }
    }

    private async Task SaveDataAsync()
    {
        // Сначала переносим значения из активного редактора DataGrid в модель строки.
        _grid.CommitEdit(DataGridEditingUnit.Cell, true);
        _grid.CommitEdit(DataGridEditingUnit.Row, true);

        SetBusy(true, "Сохранение справочника…");
        try
        {
            await _repo.SaveDeviceParametersAsync(_items.ToList());
            var rows = await _repo.GetDeviceParametersAsync();

            _items.Clear();
            foreach(var row in rows)
                _items.Add(row);

            _status.Foreground = Brushes.ForestGreen;
            _status.Text = $"Сохранено. Записей: {_items.Count}";
        }
        catch(Exception ex)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = "Ошибка сохранения";
            await Dialogs.Message(this, $"Не удалось сохранить параметры устройств:\n{ex.GetBaseException().Message}", "Ошибка");
        }
        finally
        {
            SetBusy(false, _status.Text);
            UpdateButtons();
        }
    }

    private void SetBusy(bool busy, string status)
    {
        _isBusy = busy;
        _status.Text = status;
        _addButton.IsEnabled = !busy;
        _deleteButton.IsEnabled = !busy && _grid.SelectedItem is DeviceParameterEntity;
        _saveButton.IsEnabled = !busy;
        _refreshButton.IsEnabled = !busy;
        _closeButton.IsEnabled = !busy;
        _grid.IsEnabled = !busy;
        Cursor = busy ? new Cursor(StandardCursorType.Wait) : null;
    }

    private void UpdateButtons()
    {
        _deleteButton.IsEnabled = !_isBusy && _grid.SelectedItem is DeviceParameterEntity;
    }
}
