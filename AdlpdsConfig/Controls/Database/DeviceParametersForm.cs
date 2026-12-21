using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Database;

/// <summary>Окно редактирования общего каталога параметров устройств.</summary>
public sealed class DeviceParametersForm : Window
{
    private readonly DeviceConfigRepository _repo;
    private readonly ObservableCollection<DeviceParameterCatalogRow> _items = new();
    private readonly DataGrid _grid = new();
    private readonly Button _addButton = new() { Content = "Добавить", MinWidth = 110 };
    private readonly Button _deleteButton = new() { Content = "Удалить", MinWidth = 110 };
    private readonly Button _saveButton = new() { Content = "Сохранить", MinWidth = 110 };
    private readonly Button _refreshButton = new() { Content = "Обновить", MinWidth = 110 };
    private readonly Button _closeButton = new() { Content = "Закрыть", MinWidth = 110 };
    private readonly TextBlock _status = new()
    {
        Text = "Параметров: 0",
        VerticalAlignment = VerticalAlignment.Center,
        Foreground = Brushes.DimGray
    };

    private bool _isBusy;

    /// <summary>Создаёт окно справочника параметров устройств.</summary>
    public DeviceParametersForm(DeviceConfigRepository repo)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));

        Title = "Параметры устройств";
        Width = 1500;
        Height = 820;
        MinWidth = 1100;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        BuildUi();
        Opened += async (_, _) => await LoadDataAsync();
    }

    private void BuildUi()
    {
        BuildGrid();

        var toolbar = new WrapPanel
        {
            Margin = new Thickness(8),
            Orientation = Orientation.Horizontal
        };

        foreach(var button in new[] { _addButton, _deleteButton, _saveButton, _refreshButton })
        {
            button.Margin = new Thickness(3);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            toolbar.Children.Add(button);
        }

        _addButton.Click += (_, _) => AddRow();
        _deleteButton.Click += (_, _) => DeleteSelectedRow();
        _saveButton.Click += async (_, _) => await SaveDataAsync();
        _refreshButton.Click += async (_, _) => await LoadDataAsync();
        _closeButton.Click += (_, _) => Close();

        var content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.35*, 1*"),
            RowDefinitions = new RowDefinitions("*"),
            Margin = new Thickness(8, 0, 8, 8),
            ColumnSpacing = 10
        };

        Grid.SetColumn(_grid, 0);
        content.Children.Add(_grid);

        var editor = BuildEditor();
        Grid.SetColumn(editor, 1);
        content.Children.Add(editor);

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
        root.Children.Add(content);

        Content = root;
        UpdateButtons();
    }

    private void BuildGrid()
    {
        _grid.AutoGenerateColumns = false;
        _grid.IsReadOnly = true;
        _grid.SelectionMode = DataGridSelectionMode.Single;
        _grid.GridLinesVisibility = DataGridGridLinesVisibility.All;
        _grid.HeadersVisibility = DataGridHeadersVisibility.Column;
        _grid.CanUserResizeColumns = true;
        _grid.CanUserReorderColumns = true;
        _grid.CanUserSortColumns = true;
        _grid.Margin = new Thickness(0);
        _grid.ItemsSource = _items;
        _grid.SelectionChanged += (_, _) => UpdateButtons();

        AddGridColumn("Индекс", nameof(DeviceParameterCatalogRow.Index), 0.45);
        AddGridColumn("Объект", nameof(DeviceParameterCatalogRow.ObjectType), 0.65);
        AddGridColumn("Название", nameof(DeviceParameterCatalogRow.Name), 1.2);
        AddGridColumn("JSON", nameof(DeviceParameterCatalogRow.JsonName), 1.0);
        AddGridColumn("Тип данных", nameof(DeviceParameterCatalogRow.DataType), 0.65);
        AddGridColumn("Диапазон", nameof(DeviceParameterCatalogRow.ValueRange), 0.85);
    }

    private Control BuildEditor()
    {
        var fields = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(12),
            DataContext = _grid
        };

        fields.Children.Add(new TextBlock
        {
            Text = "Свойства параметра",
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        });

        AddEditorField(fields, "Индекс", "SelectedItem.Index");
        AddEditorField(fields, "Тип объекта", "SelectedItem.ObjectType");
        AddEditorField(fields, "Тип данных", "SelectedItem.DataType");
        AddEditorField(fields, "Имя JSON", "SelectedItem.JsonName");
        AddEditorField(fields, "Название параметра", "SelectedItem.Name");
        AddEditorField(fields, "Диапазон значений", "SelectedItem.ValueRange");

        fields.Children.Add(new TextBlock
        {
            Text = "Доступ",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 8, 0, 0)
        });

        var access = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 18
        };
        access.Children.Add(CreateEditorCheckBox("GET", "SelectedItem.CanGet", isThreeState: true));
        access.Children.Add(CreateEditorCheckBox("SET", "SelectedItem.CanSet", isThreeState: true));
        fields.Children.Add(access);

        fields.Children.Add(new TextBlock
        {
            Text = "Наличие параметра в устройствах",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 8, 0, 0)
        });

        var deviceFlags = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*, *"),
            RowDefinitions = new RowDefinitions("Auto, Auto, Auto, Auto, Auto")
        };

        AddDeviceFlag(deviceFlags, "DC96", "SelectedItem.IsPresentDc96", 0, 0);
        AddDeviceFlag(deviceFlags, "DIM220", "SelectedItem.IsPresentDim220", 1, 0);
        AddDeviceFlag(deviceFlags, "ИКБ", "SelectedItem.IsPresentIkb", 0, 1);
        AddDeviceFlag(deviceFlags, "PixelGate", "SelectedItem.IsPresentPixelgate", 1, 1);
        AddDeviceFlag(deviceFlags, "MobiGate", "SelectedItem.IsPresentMobigate", 0, 2);
        AddDeviceFlag(deviceFlags, "NetGate", "SelectedItem.IsPresentNetgate", 1, 2);
        AddDeviceFlag(deviceFlags, "NetGate8", "SelectedItem.IsPresentNetgate8", 0, 3);
        AddDeviceFlag(deviceFlags, "PictGate", "SelectedItem.IsPresentPictgate", 1, 3);
        AddDeviceFlag(deviceFlags, "ПУ24", "SelectedItem.IsPresentPu24", 0, 4);
        AddDeviceFlag(deviceFlags, "ПУ6", "SelectedItem.IsPresentPu6", 1, 4);
        fields.Children.Add(deviceFlags);

        fields.Children.Add(new TextBlock
        {
            Text = "Описание параметра",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 8, 0, 0)
        });

        var description = new TextBox
        {
            MinHeight = 130,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            Watermark = "Описание назначения и особенностей параметра"
        };
        description.Bind(TextBox.TextProperty,
            new Binding("SelectedItem.Description") { Mode = BindingMode.TwoWay });
        fields.Children.Add(description);

        var scroll = new ScrollViewer
        {
            Content = fields,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        return new Border
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Child = scroll
        };
    }

    private static void AddEditorField(Panel parent, string label, string path)
    {
        parent.Children.Add(new TextBlock
        {
            Text = label,
            FontWeight = FontWeight.Medium
        });

        var editor = new TextBox { MinHeight = 32 };
        editor.Bind(TextBox.TextProperty,
            new Binding(path) { Mode = BindingMode.TwoWay });
        parent.Children.Add(editor);
    }

    private static CheckBox CreateEditorCheckBox(string label, string path, bool isThreeState = false)
    {
        var checkBox = new CheckBox
        {
            Content = label,
            IsThreeState = isThreeState
        };
        checkBox.Bind(ToggleButton.IsCheckedProperty,
            new Binding(path) { Mode = BindingMode.TwoWay });
        return checkBox;
    }

    private static void AddDeviceFlag(Grid grid, string label, string path, int column, int row)
    {
        var checkBox = CreateEditorCheckBox(label, path);
        checkBox.Margin = new Thickness(0, 3);
        Grid.SetColumn(checkBox, column);
        Grid.SetRow(checkBox, row);
        grid.Children.Add(checkBox);
    }

    private void AddGridColumn(string header, string property, double width)
    {
        _grid.Columns.Add(new DataGridTextColumn
        {
            Header = header,
            Binding = new Binding(property),
            Width = new DataGridLength(width, DataGridLengthUnitType.Star)
        });
    }

    private void AddRow()
    {
        var row = new DeviceParameterCatalogRow
        {
            Index = 0,
            ObjectType = "DEVICE",
            DataType = "U8",
            JsonName = string.Empty,
            Name = string.Empty,
            ValueRange = string.Empty,
            Description = string.Empty,
            CanGet = null,
            CanSet = null
        };

        _items.Add(row);
        _grid.SelectedItem = row;
        UpdateButtons();
        _status.Foreground = Brushes.DimGray;
        _status.Text = "Новый параметр добавлен. Заполните свойства и сохраните изменения.";
    }

    private async void DeleteSelectedRow()
    {
        if(_grid.SelectedItem is not DeviceParameterCatalogRow selected)
            return;

        var confirmed = await Dialogs.Confirm(
            this,
            $"Удалить параметр «{selected.Name}» ({selected.ObjectType}/{selected.Index})?",
            "Удаление параметра");

        if(!confirmed)
            return;

        _items.Remove(selected);
        UpdateButtons();
        _status.Text = "Параметр удалён из списка. Нажмите «Сохранить» для применения изменений.";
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

            _grid.SelectedItem = _items.FirstOrDefault();
            _status.Foreground = Brushes.DimGray;
            _status.Text = $"Параметров: {_items.Count}";
        }
        catch(Exception ex)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = "Ошибка загрузки";
            await Dialogs.Message(
                this,
                $"Не удалось загрузить параметры устройств:\n{ex.GetBaseException().Message}",
                "Ошибка");
        }
        finally
        {
            SetBusy(false, _status.Text);
            UpdateButtons();
        }
    }

    private async Task SaveDataAsync()
    {
        SetBusy(true, "Сохранение справочника…");
        try
        {
            await _repo.SaveDeviceParametersAsync(_items.ToList());
            var rows = await _repo.GetDeviceParametersAsync();

            _items.Clear();
            foreach(var row in rows)
                _items.Add(row);

            _grid.SelectedItem = _items.FirstOrDefault();
            _status.Foreground = Brushes.ForestGreen;
            _status.Text = $"Сохранено. Параметров: {_items.Count}";
        }
        catch(Exception ex)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = "Ошибка сохранения";
            await Dialogs.Message(
                this,
                $"Не удалось сохранить параметры устройств:\n{ex.GetBaseException().Message}",
                "Ошибка");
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
