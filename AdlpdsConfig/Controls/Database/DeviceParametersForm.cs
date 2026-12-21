using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Database;

/// <summary>Окно редактирования каталога параметров устройств.</summary>
public sealed class DeviceParametersForm : Window
{
    private readonly DeviceConfigRepository _repo;
    private readonly ObservableCollection<DeviceParameterCatalogRow> _items = new();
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
        Width = 1650;
        Height = 700;
        MinWidth = 1150;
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

        AddTextColumn("Индекс", nameof(DeviceParameterCatalogRow.Index), 0.45);
        AddTextColumn("Объект", nameof(DeviceParameterCatalogRow.ObjectType), 0.65);
        AddTextColumn("Тип данных", nameof(DeviceParameterCatalogRow.DataType), 0.6);
        AddTextColumn("Имя JSON", nameof(DeviceParameterCatalogRow.JsonName), 0.9);
        AddTextColumn("Название параметра", nameof(DeviceParameterCatalogRow.Name), 1.0);
        AddTextColumn("Диапазон значений", nameof(DeviceParameterCatalogRow.ValueRange), 0.9);
        AddAccessColumn("GET", nameof(DeviceParameterCatalogRow.CanGet));
        AddAccessColumn("SET", nameof(DeviceParameterCatalogRow.CanSet));
        AddPresentColumn("DC96", nameof(DeviceParameterCatalogRow.IsPresentDc96));
        AddPresentColumn("DIM220", nameof(DeviceParameterCatalogRow.IsPresentDim220));
        AddPresentColumn("ИКБ", nameof(DeviceParameterCatalogRow.IsPresentIkb));
        AddPresentColumn("PixelGate", nameof(DeviceParameterCatalogRow.IsPresentPixelgate));
        AddPresentColumn("MobiGate", nameof(DeviceParameterCatalogRow.IsPresentMobigate));
        AddPresentColumn("NetGate", nameof(DeviceParameterCatalogRow.IsPresentNetgate));
        AddPresentColumn("NetGate8", nameof(DeviceParameterCatalogRow.IsPresentNetgate8));
        AddPresentColumn("PictGate", nameof(DeviceParameterCatalogRow.IsPresentPictgate));
        AddPresentColumn("ПУ24", nameof(DeviceParameterCatalogRow.IsPresentPu24));
        AddPresentColumn("ПУ6", nameof(DeviceParameterCatalogRow.IsPresentPu6));
        AddTextColumn("Описание параметра", nameof(DeviceParameterCatalogRow.Description), 2.2);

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
            Width = new DataGridLength(0.5, DataGridLengthUnitType.Star)
        });
    }

    private void AddPresentColumn(string header, string property)
    {
        _grid.Columns.Add(new DataGridCheckBoxColumn
        {
            Header = header,
            Binding = new Binding(property) { Mode = BindingMode.TwoWay },
            Width = new DataGridLength(0.55, DataGridLengthUnitType.Star)
        });
    }

    private void AddRow()
    {
        var row = new DeviceParameterCatalogRow
        {
            Index = 0, ObjectType = "DEVICE",
            CanGet = null, CanSet = null, DataType = "U8",
            JsonName = "", Name = "", ValueRange = "", Description = ""
        };
        _items.Add(row);
        _grid.SelectedItem = row;
        UpdateButtons();
        _status.Text = "Добавлена новая связь. Заполните поля и нажмите «Сохранить».";
    }

    private void DeleteSelectedRow()
    {
        if(_grid.SelectedItem is not DeviceParameterCatalogRow selected)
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
            _status.Text = $"Параметров: {_items.Count}";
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
            _status.Text = $"Сохранено. Параметров: {_items.Count}";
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
        _deleteButton.IsEnabled = !busy && _grid.SelectedItem is DeviceParameterCatalogRow;
        _saveButton.IsEnabled = !busy;
        _refreshButton.IsEnabled = !busy;
        _closeButton.IsEnabled = !busy;
        _grid.IsEnabled = !busy;
        Cursor = busy ? new Cursor(StandardCursorType.Wait) : null;
    }

    private void UpdateButtons()
    {
        _deleteButton.IsEnabled = !_isBusy && _grid.SelectedItem is DeviceParameterCatalogRow;
    }
}
