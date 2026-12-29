using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;

namespace AdlpdsConfig.Controls;

/// <summary>Элемент списка для колонки-выпадающего списка: значение + подпись.</summary>
public sealed record ComboItem(int Value, string Name);

/// <summary>Элемент списка для колонки-выпадающего списка: строковое значение + подпись.</summary>
public sealed record StringComboItem(string Value, string Name);

/// <summary>
/// Редактируемая таблица с кнопками «Добавить»/«Удалить». Замена DataGridView с AllowUserToAddRows:
/// в Avalonia строки-«заготовки» для новой записи нет, поэтому добавление вынесено в кнопки.
/// Колонки задаются явно (заголовок + имя свойства), а не автогенерацией.
/// </summary>
public class EditableGrid<T> : DockPanel where T : class
{
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };

    public DataGrid Grid { get; }

    public ObservableCollection<T> Items { get; }

    /// <summary>Фабрика новой строки (кнопка «Добавить»). Если null — кнопка скрыта.</summary>
    public Func<T>? CreateItem { get; }

    public EditableGrid(IEnumerable<T> source, Func<T>? createItem = null, bool allowRemove = true)
    {
        Items = new ObservableCollection<T>(source);
        CreateItem = createItem;

        Grid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = false,
            CanUserSortColumns = false,
            CanUserReorderColumns = false,
            CanUserResizeColumns = true,
            SelectionMode = DataGridSelectionMode.Extended,
            GridLinesVisibility = DataGridGridLinesVisibility.All,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            ItemsSource = Items
        };

        if(createItem != null || allowRemove)
        {
            if(createItem != null)
            {
                var add = new Button { Content = "Добавить", MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
                add.Click += (_, _) =>
                {
                    Grid.CommitEdit();
                    var row = createItem();
                    Items.Add(row);
                    Grid.SelectedItem = row;
                    Grid.ScrollIntoView(row, Grid.Columns.Count > 0 ? Grid.Columns[0] : null);
                };
                _buttons.Children.Add(add);
            }

            if(allowRemove)
            {
                var remove = new Button { Content = "Удалить", MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
                remove.Click += (_, _) =>
                {
                    Grid.CommitEdit();
                    var selected = Grid.SelectedItems.Cast<T>().ToList();
                    foreach(var row in selected)
                        Items.Remove(row);
                };
                _buttons.Children.Add(remove);
            }

            SetDock(_buttons, Dock.Bottom);
            Children.Add(_buttons);
        }

        Children.Add(Grid);
    }

    /// <summary>Завершает редактирование текущей ячейки (вызывать перед чтением <see cref="Items"/>).</summary>
    public void Commit() => Grid.CommitEdit();

    private static DataGridLength Auto => DataGridLength.Auto;

    public EditableGrid<T> AddText(string header, string path, bool readOnly = false, double width = 0)
    {
        Grid.Columns.Add(new DataGridTextColumn
        {
            Header = header,
            Binding = new Binding(path) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay },
            IsReadOnly = readOnly,
            Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        return this;
    }

    public EditableGrid<T> AddCheck(string header, string path, bool readOnly = false)
    {
        Grid.Columns.Add(new DataGridCheckBoxColumn
        {
            Header = header,
            Binding = new Binding(path) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay },
            IsReadOnly = readOnly,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        return this;
    }

    /// <summary>Колонка с выпадающим списком (аналог DataGridViewComboBoxColumn) для int-свойства.</summary>
    public EditableGrid<T> AddCombo(string header, string path, IReadOnlyList<ComboItem> items)
    {
        var toName = new FuncValueConverter<object?, string?>(v =>
            items.FirstOrDefault(i => v != null && i.Value == System.Convert.ToInt32(v))?.Name ?? v?.ToString());

        Grid.Columns.Add(new DataGridTemplateColumn
        {
            Header = header,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            CellTemplate = new FuncDataTemplate<object>((_, _) =>
            {
                var tb = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
                tb.Bind(TextBlock.TextProperty, new Binding(path) { Converter = toName });
                return tb;
            }),
            CellEditingTemplate = new FuncDataTemplate<object>((_, _) =>
            {
                var cb = new ComboBox
                {
                    ItemsSource = items,
                    SelectedValueBinding = new Binding(nameof(ComboItem.Value)),
                    DisplayMemberBinding = new Binding(nameof(ComboItem.Name)),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                cb.Bind(ComboBox.SelectedValueProperty, new Binding(path) { Mode = BindingMode.TwoWay });
                return cb;
            })
        });
        return this;
    }

    /// <summary>Колонка с выпадающим списком для строкового свойства.</summary>
    public EditableGrid<T> AddCombo(string header, string path, IReadOnlyList<StringComboItem> items)
    {
        var toName = new FuncValueConverter<object?, string?>(v =>
            items.FirstOrDefault(i => string.Equals(
                i.Value, v?.ToString(), StringComparison.OrdinalIgnoreCase))?.Name ?? v?.ToString());

        Grid.Columns.Add(new DataGridTemplateColumn
        {
            Header = header,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            CellTemplate = new FuncDataTemplate<object>((_, _) =>
            {
                var tb = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
                tb.Bind(TextBlock.TextProperty, new Binding(path) { Converter = toName });
                return tb;
            }),
            CellEditingTemplate = new FuncDataTemplate<object>((_, _) =>
            {
                var cb = new ComboBox
                {
                    ItemsSource = items,
                    SelectedValueBinding = new Binding(nameof(StringComboItem.Value)),
                    DisplayMemberBinding = new Binding(nameof(StringComboItem.Name)),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                cb.Bind(ComboBox.SelectedValueProperty, new Binding(path) { Mode = BindingMode.TwoWay });
                return cb;
            })
        });
        return this;
    }

    /// <summary>Следующий свободный номер: максимум по выбранному свойству + 1.</summary>
    public int Next(Func<T, int> selector) => Items.Count == 0 ? 1 : Items.Max(selector) + 1;
}
