using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ADLDeviceEmulator.Models;

namespace ADLDeviceEmulator;

public enum DevicePartKind
{
    DeviceParameters,
    ExecChannels,
    Streams,
    ControlChannels,
    Groups,
    Pictures,
    Buttons,
    PixelgateChannels,
    GateConveyors,
    Igmp
}

public sealed partial class DevicePartEditorWindow : Window
{
    private VirtualDeviceConfig? _config;
    private DevicePartKind _kind;
    private IList? _rows;
    private Type? _rowType;
    private Func<object>? _createRow;
    private Action? _commit;
    private VirtualDeviceParameters? _workingParameters;
    private readonly List<(PropertyInfo Property, Control Editor)> _parameterEditors = new();

    // Конструктор без параметров нужен XAML-предпросмотру Avalonia.
    public DevicePartEditorWindow()
    {
        InitializeComponent();
        WireEvents();
    }

    public DevicePartEditorWindow(VirtualDeviceConfig config, DevicePartKind kind)
    {
        InitializeComponent();
        WireEvents();
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _kind = kind;
        _config.EnsurePartsInitialized();
        ConfigureEditor();
    }

    private void WireEvents()
    {
        _grid.AutoGeneratingColumn += Grid_AutoGeneratingColumn;
        _addButton.Click += (_, _) => AddRow();
        _removeButton.Click += (_, _) => RemoveRows();
        _saveButton.Click += async (_, _) => await SaveAsync();
        _cancelButton.Click += (_, _) => Close(false);
    }

    /// <summary>
    /// Повторяет поведение DataGridView + атрибутов модели: [Browsable(false)] скрывает колонку,
    /// [DisplayName] задаёт заголовок, свойства только для чтения не редактируются.
    /// </summary>
    private void Grid_AutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        PropertyInfo? property = _rowType?.GetProperty(e.PropertyName);
        if(property == null || property.GetCustomAttribute<BrowsableAttribute>()?.Browsable == false)
        {
            e.Cancel = true;
            return;
        }

        e.Column.Header = property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? property.Name;
        if(!property.CanWrite)
            e.Column.IsReadOnly = true;
    }

    private void ConfigureEditor()
    {
        if(_config == null) return;

        Title = $"{PartTitle(_kind)} — {_config.Display}";
        _titleLabel.Text = $"{PartTitle(_kind)} устройства «{_config.DeviceName}»";

        switch(_kind)
        {
            case DevicePartKind.DeviceParameters:
                _workingParameters = _config.Parameters.Clone();
                BuildParameterEditor(_workingParameters);
                _paramScroll.IsVisible = true;
                _grid.IsVisible = false;
                _addButton.IsVisible = false;
                _removeButton.IsVisible = false;
                _hintLabel.Text = "Параметры соответствуют идентификаторам ParamCode из ADLPDS.";
                _commit = () =>
                {
                    ApplyParameterEditors();
                    _config.Parameters = _workingParameters!;
                };
                break;

            case DevicePartKind.ExecChannels:
                BindRows(_config.ExecChannels, x => x.Clone(),
                    () => new EmulatorExecChannel { Name = "Новый канал", Control = "adlp", StreamId = VirtualDeviceConfig.PackStreamId("device", 0), Limit = 100 },
                    rows => _config.ExecChannels = rows);
                _hintLabel.Text = "Локальный номер — индекс объекта протокола; GlobalIndex — глобальный индекс ADLDC.";
                break;

            case DevicePartKind.Streams:
                BindRows(_config.Streams, x => x.Clone(),
                    () => new EmulatorStream { Protocol = "dmx", Address = 1 },
                    rows => _config.Streams = rows);
                _hintLabel.Text = "PackedId формируется автоматически из Protocol и Universe.";
                break;

            case DevicePartKind.ControlChannels:
                BindRows(_config.ControlChannels, x => x.Clone(),
                    () => new EmulatorControlChannel { Name = "Новый канал ПУ", Type = 1 },
                    rows => _config.ControlChannels = rows);
                _hintLabel.Text = "Type: 0 — нет, 1 — канал, 2 — группа, 3 — картина.";
                break;

            case DevicePartKind.Groups:
                BindRows(_config.Groups, x => x.Clone(),
                    () => new EmulatorGroup(),
                    rows => _config.Groups = rows);
                _hintLabel.Text = "В Channels укажи индексы каналов через запятую. Протокол содержит до 100 слотов на группу.";
                break;

            case DevicePartKind.Pictures:
                BindRows(_config.Pictures, x => x.Clone(),
                    () => new EmulatorPicture(),
                    rows => _config.Pictures = rows);
                _hintLabel.Text = "Картины передают имя и параметры Fade, Preset, Mux.";
                break;

            case DevicePartKind.Buttons:
                BindRows(_config.Buttons, x => x.Clone(),
                    () => new EmulatorControlButton { Page = 1 },
                    rows => _config.Buttons = rows);
                _hintLabel.Text = "Кнопки цветного ПУ: страница, локальный канал, координаты, иконка и цвет.";
                break;

            case DevicePartKind.PixelgateChannels:
                BindRows(_config.PixelgateChannels, x => x.Clone(),
                    () => new EmulatorPixelgateChannel { Name = "Новая линия" },
                    rows => _config.PixelgateChannels = rows);
                _hintLabel.Text = "PARAM_OBJECT_PIXELGATE_CHANNEL: локальный номер, имя и глобальный индекс линии.";
                break;

            case DevicePartKind.GateConveyors:
                BindRows(_config.GateConveyors, x => x.Clone(),
                    () => new EmulatorGateConveyor(),
                    rows => _config.GateConveyors = rows);
                _hintLabel.Text = "Поля U32 передаются как есть. Дополнительные Frequency/Timeouted/RdmEnabled пока локальные: их ParamCode в используемом LiveConfigCodec отсутствуют.";
                break;

            case DevicePartKind.Igmp:
                BindRows(_config.IgmpEntries, x => x.Clone(),
                    () => new EmulatorIgmpEntry(),
                    rows =>
                    {
                        _config.IgmpEntries = rows.OrderBy(x => x.Slot).ToList();
                        _config.Subscriptions = string.Join(";", _config.IgmpEntries
                            .Where(x => !string.IsNullOrWhiteSpace(x.Address))
                            .OrderBy(x => x.Slot)
                            .Select(x => x.Address.Trim()));
                        _config.PartsModelInitialized = true;
                    });
                _hintLabel.Text = "Слоты IGMP 1–32. Адрес должен быть IPv4 multicast (224.0.0.0–239.255.255.255).";
                break;
        }
    }

    private void BindRows<T>(List<T> source, Func<T, T> clone, Func<T> factory, Action<List<T>> assign)
        where T : class, ILocalPart
    {
        var binding = new ObservableCollection<T>(source.Select(clone));
        _rows = binding;
        _rowType = typeof(T); // нужен обработчику AutoGeneratingColumn до назначения ItemsSource
        _createRow = () =>
        {
            T row = factory();
            row.Local = NextLocal();
            return row;
        };
        _commit = () => assign(binding.ToList());
        _grid.ItemsSource = binding;
        _paramScroll.IsVisible = false;
        _grid.IsVisible = true;
    }

    private int NextLocal()
    {
        if(_rows == null) return 1;
        int max = 0;
        foreach(object? row in _rows)
            if(row is ILocalPart local)
                max = Math.Max(max, local.Local);
        return max + 1;
    }

    private void AddRow()
    {
        if(_rows == null || _createRow == null) return;
        object row = _createRow();
        _rows.Add(row);
        _grid.SelectedItem = row;
        _grid.ScrollIntoView(row, _grid.Columns.Count > 0 ? _grid.Columns[0] : null);
    }

    private void RemoveRows()
    {
        if(_rows == null) return;
        var selected = _grid.SelectedItems.Cast<object>().ToList();
        if(selected.Count == 0 && _grid.SelectedItem is object current)
            selected.Add(current);

        foreach(object row in selected)
            _rows.Remove(row);
    }

    // ---------- «Параметры протокола» (замена PropertyGrid) ----------

    private void BuildParameterEditor(VirtualDeviceParameters parameters)
    {
        _paramPanel.Children.Clear();
        _parameterEditors.Clear();

        var properties = typeof(VirtualDeviceParameters)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(x => x.CanRead && x.CanWrite)
            .ToList();

        foreach(var group in properties.GroupBy(x => x.GetCustomAttribute<CategoryAttribute>()?.Category ?? "Прочее"))
        {
            _paramPanel.Children.Add(new TextBlock
            {
                Text = group.Key,
                FontWeight = Avalonia.Media.FontWeight.Bold,
                Margin = new Thickness(0, 10, 0, 2)
            });

            var grid = new Grid { RowSpacing = 6, ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition(280, GridUnitType.Pixel));
            grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            int row = 0;
            foreach(var property in group)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                var label = new TextBlock
                {
                    Text = property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? property.Name,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetRow(label, row);
                grid.Children.Add(label);

                Control editor = CreateParameterEditor(property, parameters);
                Grid.SetRow(editor, row);
                Grid.SetColumn(editor, 1);
                grid.Children.Add(editor);

                _parameterEditors.Add((property, editor));
                row++;
            }
            _paramPanel.Children.Add(grid);
        }
    }

    private static Control CreateParameterEditor(PropertyInfo property, object source)
    {
        object? value = property.GetValue(source);
        Type type = property.PropertyType;

        if(type == typeof(bool))
            return new CheckBox { IsChecked = value is true };

        if(type == typeof(int) || type == typeof(uint))
        {
            return new NumericUpDown
            {
                FormatString = "0",
                Minimum = type == typeof(int) ? int.MinValue : 0,
                Maximum = type == typeof(int) ? int.MaxValue : uint.MaxValue,
                Value = Convert.ToDecimal(value ?? 0),
                Width = 220,
                HorizontalAlignment = HorizontalAlignment.Left
            };
        }

        return new TextBox { Text = value?.ToString() ?? string.Empty };
    }

    private void ApplyParameterEditors()
    {
        if(_workingParameters == null) return;

        foreach(var (property, editor) in _parameterEditors)
        {
            object? value = editor switch
            {
                CheckBox checkBox => checkBox.IsChecked == true,
                NumericUpDown number => Convert.ChangeType(Math.Round(number.Value ?? 0), property.PropertyType),
                TextBox text => text.Text ?? string.Empty,
                _ => null
            };
            if(value != null)
                property.SetValue(_workingParameters, value);
        }
    }

    // ---------- Сохранение и проверка ----------

    private async Task SaveAsync()
    {
        if(_config == null || _commit == null) return;

        _grid.CommitEdit(); // завершить редактирование текущей ячейки
        if(!await ValidateRowsAsync()) return;

        _commit();
        _config.SyncLegacyChannelIndexes();
        Close(true);
    }

    private Task Warn(string message) => Dialogs.MessageAsync(this, Title, message);

    private async Task<bool> ValidateRowsAsync()
    {
        if(_rows == null) return true;

        var localValues = _rows.Cast<object>().OfType<ILocalPart>().Select(x => x.Local).ToList();
        if(localValues.Any(x => x < 1 || x > ushort.MaxValue) || localValues.Distinct().Count() != localValues.Count)
        {
            await Warn("Локальные номера должны быть уникальными числами от 1 до 65535.");
            return false;
        }

        if(_kind == DevicePartKind.Igmp)
        {
            var rows = _rows.Cast<EmulatorIgmpEntry>().ToList();
            if(rows.Count > 32 || rows.Any(x => x.Slot > 32))
            {
                await Warn("Допускается не более 32 IGMP-слотов с номерами 1–32.");
                return false;
            }
            if(rows.Any(x => !string.IsNullOrWhiteSpace(x.Address) && !IsMulticastAddress(x.Address)))
            {
                await Warn("Каждый заполненный IGMP-адрес должен быть IPv4 multicast (224.0.0.0–239.255.255.255). Пустые слоты разрешены.");
                return false;
            }
            var nonEmptyAddresses = rows
                .Where(x => !string.IsNullOrWhiteSpace(x.Address))
                .Select(x => x.Address.Trim())
                .ToList();
            if(nonEmptyAddresses.Distinct(StringComparer.OrdinalIgnoreCase).Count() != nonEmptyAddresses.Count)
            {
                await Warn("Один multicast-адрес нельзя указывать в нескольких слотах.");
                return false;
            }
        }

        int? maxRows = _kind switch
        {
            DevicePartKind.ExecChannels => 24,
            DevicePartKind.ControlChannels => 48,
            DevicePartKind.Groups => 24,
            DevicePartKind.Pictures => 24,
            DevicePartKind.Buttons => 96,
            DevicePartKind.PixelgateChannels => 20,
            DevicePartKind.Igmp => 32,
            _ => null
        };
        if(maxRows.HasValue && _rows.Count > maxRows.Value)
        {
            await Warn($"Для этого раздела допускается максимум {maxRows.Value} записей.");
            return false;
        }

        if(_kind == DevicePartKind.Groups && _rows.Cast<EmulatorGroup>().Any(x =>
            (x.Channels ?? string.Empty)
                .Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Length > 100))
        {
            await Warn("В группе допускается максимум 100 каналов.");
            return false;
        }

        return true;
    }

    private static bool IsMulticastAddress(string value)
    {
        if(!IPAddress.TryParse((value ?? string.Empty).Trim(), out var ip) ||
           ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        byte first = ip.GetAddressBytes()[0];
        return first >= 224 && first <= 239;
    }

    private static string PartTitle(DevicePartKind kind) => kind switch
    {
        DevicePartKind.DeviceParameters => "Параметры протокола",
        DevicePartKind.ExecChannels => "Каналы EXEC",
        DevicePartKind.Streams => "Потоки",
        DevicePartKind.ControlChannels => "Каналы ПУ",
        DevicePartKind.Groups => "Группы",
        DevicePartKind.Pictures => "Картины",
        DevicePartKind.Buttons => "Кнопки ПУ",
        DevicePartKind.PixelgateChannels => "Каналы PixelGate",
        DevicePartKind.GateConveyors => "Конвейеры Gate",
        DevicePartKind.Igmp => "IGMP-подписки",
        _ => "Часть устройства"
    };
}
