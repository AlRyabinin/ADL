using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using AdlpdsConfig.Controls;
using AdlpdsConfig.Controls.Devices;
using AdlpdsConfig.Service;
using AdlpLib.Configuration.Application;
using AdlpLib.Models.Devices;
using AdlpdsConfig.Utils;
using AdlpLib.Core;
using AdlpLib.LiveConfig;

namespace AdlpdsConfig;

/// <summary>
/// Редактор конфигурации управляющего устройства (ПУ).
/// Каналы, группы, картины; у цветного ПУ — дополнительно кнопки и настройки экрана.
/// Источники: устройство (живой GET_PARAM), дефолт, файл, пресет из базы.
/// </summary>
internal sealed class fPuEditor : Window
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
    private readonly bool HasDevice;
    private readonly bool IsColor;
    private bool _offlineEditMode;
    private LiveControlConfig? _offlineInitialConfig;
    private DeviceConfigDtoBase? _offlineDevice;
    private readonly DeviceIdentitySelector? _identitySelector;
    private readonly Func<DeviceConfigDtoBase, LiveControlConfig, Task>? _offlineSaveAsync;
    private Task _identityLoadTask = Task.CompletedTask;

    /// <summary>Конфигурация, принятая пользователем в режиме редактирования из группы.</summary>
    public LiveControlConfig? ResultConfig { get; private set; }
    private bool _closed;

    private EditableGrid<LiveControlChannelCfg> Channels = null!;
    private EditableGrid<LiveControlGroupCfg> Groups = null!;
    private EditableGrid<LiveControlPictureCfg> Pictures = null!;
    private List<LiveControlButtonCfg> _buttonItems = new();
    private readonly ContentControl _hostChannels = new(), _hostGroups = new(), _hostPictures = new(), _hostButtons = new();

    private const double ButtonCanvasWidth = 800;
    private const double ButtonCanvasHeight = 490;
    private const double ButtonVisualWidth = 120;
    private const double ButtonVisualHeight = 110;
    private const int ButtonGridColumns = 6;
    private const int ButtonGridRows = 4;
    private const int ButtonGridCapacity = ButtonGridColumns * ButtonGridRows;

    /// <summary>Иконки кнопок цветного ПУ в том же порядке, что и массив chanImages прошивки.</summary>
    private static readonly (int Index, string Name, string FileName)[] ButtonIconDefinitions =
    {
        (1, "Переключатель", "01_switch_power.png"),
        (2, "Солнце", "02_sun.png"),
        (3, "Лампочка", "03_bulb.png"),
        (4, "Прожектор", "04_spotlight.png"),
        (5, "Шары", "05_balls.png"),
        (6, "Люстра", "06_chandelier.png")
    };

    private static readonly Dictionary<int, Bitmap?> ButtonIconBitmapCache = new();

    private bool _gridLayoutEnabled;
    private readonly Dictionary<int, (int X, int Y)> _freeButtonPositions = new();

    private readonly Canvas _buttonCanvas = new()
    {
        Width = ButtonCanvasWidth,
        Height = ButtonCanvasHeight,
        Background = Brushes.White,
        ClipToBounds = true
    };

    private readonly NumericUpDown _udCanvasPage = new()
    {
        Minimum = 1, Maximum = 4, Value = 1, FormatString = "0", Width = 150
    };
    private readonly ComboBox _buttonLayoutMode = new()
    {
        Width = 250,
        ItemsSource = new[] { "Свободное перемещение", "Сетка 6 × 4" },
        SelectedIndex = 0
    };
    private readonly NumericUpDown _udButtonPage = new()
    {
        Minimum = 1, Maximum = 4, Value = 1, FormatString = "0", Width = 150
    };
    private readonly NumericUpDown _udButtonChannel = new()
    {
        Minimum = 0, Maximum = ushort.MaxValue, Value = 1, FormatString = "0", Width = 150
    };
    private readonly NumericUpDown _udButtonX = new()
    {
        Minimum = 0, Maximum = 680, Value = 16, FormatString = "0", Width = 150
    };
    private readonly NumericUpDown _udButtonY = new()
    {
        Minimum = 0, Maximum = 380, Value = 16, FormatString = "0", Width = 150
    };
    private readonly ComboBox _buttonIconSelector = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        MinWidth = 180
    };
    private readonly NumericUpDown _udButtonColor = new()
    {
        Minimum = 0, Maximum = byte.MaxValue, Value = 0, FormatString = "0", Width = 150
    };

    private readonly Button _addButton = new()
    {
        Content = "Добавить",
        MinWidth = 120,
        HorizontalContentAlignment = HorizontalAlignment.Center
    };
    private readonly Button _removeButton = new()
    {
        Content = "Удалить",
        MinWidth = 120,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        IsEnabled = false
    };
    private readonly ComboBox _buttonSelector = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly TextBlock _buttonEditorTitle = new()
    {
        Text = "Кнопка не выбрана",
        FontWeight = FontWeight.SemiBold,
        Margin = new Thickness(0, 0, 0, 4)
    };

    private readonly Dictionary<int, Border> _buttonVisuals = new();
    private LiveControlButtonCfg? _selectedButton;
    private LiveControlButtonCfg? _draggingButton;
    private Border? _draggingVisual;
    private Point _dragOffset;
    private int _dragStartX;
    private int _dragStartY;
    private bool _syncingButtonEditor;

    private readonly NumericUpDown udBlock = new() { Minimum = 1, Maximum = 999, Value = 1, FormatString = "0", Width = 120 };
    private readonly TextBlock lBaseChannel = new() { Text = "Блок 1: базовый канал 1", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock lStatus = new() { Margin = new Thickness(12, 6) };

    private NumericUpDown udPriority = null!, udPicSwitch = null!, udPageCount = null!,
        udBrightness = null!, udBrightnessSleep = null!, udSleepTimeout = null!;
    private CheckBox chkSwapX = null!, chkSwapY = null!;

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

    public fPuEditor(
        AdlpdsService svc,
        Device? device,
        Guid dbKey,
        IDeviceConfigStore? store,
        bool? isColorPanel = null,
        DeviceConfigDtoBase? offlineDevice = null,
        DeviceConfigRepository? repository = null,
        Func<DeviceConfigDtoBase, LiveControlConfig, Task>? saveAsync = null)
    {
        Svc = svc;
        Device = device;
        DbKey = dbKey;
        Store = store;
        HasDevice = device != null;
        IsColor = isColorPanel ?? LiveDeviceTypes.IsColorPanel(device?.Name ?? "");
        _offlineDevice = offlineDevice;
        _identitySelector = offlineDevice != null && repository != null
            ? new DeviceIdentitySelector(offlineDevice, repository)
            : null;
        _offlineSaveAsync = saveAsync;

        Title = HasDevice
            ? $"Редактор управляющего устройства — {Device!.Name} ({Device.Endpoint})"
            : "Редактор управляющего устройства";
        Width = 1200;
        Height = 760;
        MinWidth = 1120;
        MinHeight = 650;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        BuildLayout();
        SetGrids(new(), new(), new(), new());
        UpdateBaseChannel();

        Opened += (_, _) => OnLoaded();
        Closed += (_, _) => _closed = true;
    }

    /// <summary>
    /// Открывает тот же редактор ПУ без привязки к онлайн-устройству.
    /// Значения загружаются из сохранённой конфигурации, результат возвращается вызывающему коду.
    /// </summary>
    public fPuEditor(
        AdlpdsService svc,
        LiveControlConfig initialConfig,
        bool isColorPanel,
        DeviceConfigDtoBase? offlineDevice = null,
        DeviceConfigRepository? repository = null,
        Func<DeviceConfigDtoBase, LiveControlConfig, Task>? saveAsync = null)
        : this(svc, null, Guid.Empty, null, isColorPanel, offlineDevice, repository, saveAsync)
    {
        _offlineEditMode = true;
        udBlock.IsEnabled = false;
        _offlineInitialConfig = initialConfig ?? throw new ArgumentNullException(nameof(initialConfig));
        Title = isColorPanel
            ? "Редактор конфигурации — цветной ПУ"
            : "Редактор конфигурации — ПУ";
        bClose.Content = "Сохранить";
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

        tabs.Items.Add(new TabItem { Header = "Каналы", Content = _hostChannels });
        tabs.Items.Add(new TabItem { Header = "Группы", Content = _hostGroups });
        tabs.Items.Add(new TabItem { Header = "Картины", Content = _hostPictures });

        if(IsColor)
            tabs.Items.Add(new TabItem { Header = "Кнопки", Content = _hostButtons });

        tabs.Items.Add(new TabItem
        {
            Header = "Параметры",
            Content = BuildSettingsTab()
        });

        if(_identitySelector != null)
        {
            tabs.Items.Add(new TabItem
            {
                Header = "SID / UUID",
                Content = _identitySelector.View
            });
        }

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

        miDefault.Click += (_, _) =>
            LoadConfig(LiveConfigDefaults.CreateControlDefault((int)(udBlock.Value ?? 1), IsColor));

        miRead.Click += async (_, _) => await ReadAsync();
        miWrite.Click += async (_, _) => await WriteAsync();
        miOpenFile.Click += async (_, _) => await OpenFileAsync();
        miSaveFile.Click += async (_, _) => await SaveFileAsync();
        miLoadPreset.Click += async (_, _) => await LoadPresetAsync();
        miSavePreset.Click += async (_, _) => await SavePresetAsync();

        bClose.Click += async (_, _) => await CloseEditorAsync();

        miRead.IsEnabled = HasDevice;
        miWrite.IsEnabled = HasDevice;
        miLoadPreset.IsEnabled = Store?.GetCurrentPreset(DbKey)?.Control != null;
    }

    private Control BuildSettingsTab()
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("260,Auto"), RowSpacing = 8, Margin = new Thickness(16) };

        NumericUpDown AddRow(string label, decimal min, decimal max, decimal value, decimal step = 1)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int r = table.RowDefinitions.Count - 1;
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            var num = new NumericUpDown { Minimum = min, Maximum = max, Value = value, Increment = step, FormatString = "0", Width = 140 };
            Grid.SetRow(lbl, r); Grid.SetRow(num, r); Grid.SetColumn(num, 1);
            table.Children.Add(lbl); table.Children.Add(num);
            return num;
        }

        CheckBox AddCheckRow(string label)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            int r = table.RowDefinitions.Count - 1;
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            var checkBox = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(lbl, r); Grid.SetRow(checkBox, r); Grid.SetColumn(checkBox, 1);
            table.Children.Add(lbl); table.Children.Add(checkBox);
            return checkBox;
        }

        udPriority = AddRow("Приоритет", 0, 254, 5);
        udPicSwitch = AddRow("Переход между картинами, мс", 0, 20000, 0, 10);
        udPageCount = AddRow("Число страниц", 1, 4, 1);
        chkSwapX = AddCheckRow("Поменять ось X сенсора");
        chkSwapY = AddCheckRow("Поменять ось Y сенсора");
        udBrightness = AddRow("Яркость, %", 0, 100, 100);
        udBrightnessSleep = AddRow("Яркость при сне, %", 0, 100, 100);
        udSleepTimeout = AddRow("Время до сна, с", 0, 120, 0);

        return new ScrollViewer { Content = table };
    }

    private async Task CloseEditorAsync()
    {
        if(!_offlineEditMode)
        {
            Close();
            return;
        }

        if(_identitySelector != null)
        {
            await _identityLoadTask;
            if(!await _identitySelector.ApplySelectionAsync(this))
                return;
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

    private Task Info(string text) => Dialogs.Message(this, text, Title ?? "");

    private void SetGrids(List<LiveControlChannelCfg> ch, List<LiveControlGroupCfg> gr,
                          List<LiveControlPictureCfg> pic, List<LiveControlButtonCfg> btn)
    {
        Channels = new EditableGrid<LiveControlChannelCfg>(ch, createItem: null, allowRemove: false);
        Channels.AddText("№", "Local", readOnly: true).AddText("Имя", "Name").AddText("ADLDC-номер", "Index")
            .AddCombo("Тип", "Type", new[]
            {
                new ComboItem((int)ChannelType.CHTYPE_NONE, "Нет"),
                new ComboItem((int)ChannelType.CHTYPE_CHANNEL, "Канал"),
                new ComboItem((int)ChannelType.CHTYPE_GROUP, "Группа"),
                new ComboItem((int)ChannelType.CHTYPE_PICTURE, "Картина")
            });
        // После редактирования ADL-индекса обновляем видимость кнопок на макете.
        Channels.Grid.CellEditEnded += (_, _) => RefreshButtonCanvas();
        _hostChannels.Content = Channels;

        EditableGrid<LiveControlGroupCfg>? groups = null;
        groups = Groups = new EditableGrid<LiveControlGroupCfg>(gr,
            () => new LiveControlGroupCfg { Local = groups!.Next(x => x.Local), Index = groups.Next(x => x.Index) });
        groups.AddText("№", "Local", readOnly: true).AddText("Индекс", "Index").AddText("Каналы", "ChannelsText");
        _hostGroups.Content = groups;

        EditableGrid<LiveControlPictureCfg>? pictures = null;
        pictures = Pictures = new EditableGrid<LiveControlPictureCfg>(pic,
            () => new LiveControlPictureCfg { Local = pictures!.Next(x => x.Local) });
        pictures.AddText("№", "Local", readOnly: true).AddText("Имя", "Name");
        _hostPictures.Content = pictures;

        _buttonItems = btn.OrderBy(x => x.Page).ThenBy(x => x.Local).ToList();
        _selectedButton = null;

        // При повторной загрузке конфигурации обновляем снимок свободных координат.
        _freeButtonPositions.Clear();
        if(_gridLayoutEnabled)
        {
            foreach(var button in _buttonItems)
                _freeButtonPositions[button.Local] = (button.PosX, button.PosY);
        }

        // При загрузке конфигурации показываем первую страницу, на которой есть кнопки.
        int initialPage = _buttonItems.FirstOrDefault(IsButtonConfigured)?.Page
            ?? _buttonItems.FirstOrDefault()?.Page
            ?? 1;
        _syncingButtonEditor = true;
        try
        {
            SetUpDown(_udCanvasPage, initialPage);
        }
        finally
        {
            _syncingButtonEditor = false;
        }

        if(IsColor && _hostButtons.Content == null)
            _hostButtons.Content = BuildButtonsTab();

        UpdateButtonEditor();
        RefreshButtonCanvas();
    }

    /// <summary>Заполняет список выбора доступными иконками прошивки.</summary>
    private void BuildButtonIconSelectorItems()
    {
        _buttonIconSelector.Items.Clear();
        AddButtonIconSelectorItem(0, "Без изображения", null);

        foreach(var option in ButtonIconDefinitions)
            AddButtonIconSelectorItem(option.Index, option.Name, GetButtonIconBitmap(option.Index));
    }

    /// <summary>Добавляет строку выбора с миниатюрой иконки.</summary>
    private void AddButtonIconSelectorItem(int index, string name, Bitmap? bitmap)
    {
        var itemContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 8
        };

        if(bitmap != null)
        {
            itemContent.Children.Add(new Image
            {
                Source = bitmap,
                Width = 30,
                Height = 30,
                Stretch = Stretch.Uniform
            });
        }
        else
        {
            itemContent.Children.Add(new Border
            {
                Width = 30,
                Height = 30,
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Gray,
                CornerRadius = new CornerRadius(3),
                Child = new TextBlock
                {
                    Text = "—",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = Avalonia.Media.TextAlignment.Center
                }
            });
        }

        itemContent.Children.Add(new TextBlock
        {
            Text = name,
            VerticalAlignment = VerticalAlignment.Center
        });

        _buttonIconSelector.Items.Add(new ComboBoxItem
        {
            Content = itemContent,
            Tag = index
        });
    }

    /// <summary>Загружает PNG-ресурс и кэширует Bitmap для повторного использования.</summary>
    private static Bitmap? GetButtonIconBitmap(int index)
    {
        if(index <= 0)
            return null;

        if(ButtonIconBitmapCache.TryGetValue(index, out var cached))
            return cached;

        var option = ButtonIconDefinitions.FirstOrDefault(x => x.Index == index);
        if(option.Index == 0)
            return null;

        try
        {
            var uri = new Uri($"avares://AdlpdsConfig/Assets/ButtonIcons/{option.FileName}");
            using var stream = AssetLoader.Open(uri);
            var bitmap = new Bitmap(stream);
            ButtonIconBitmapCache[index] = bitmap;
            return bitmap;
        }
        catch(Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Не удалось загрузить иконку кнопки {index}: {ex.GetBaseException().Message}");
            ButtonIconBitmapCache[index] = null;
            return null;
        }
    }

    /// <summary>Возвращает отображаемое имя иконки.</summary>
    private static string GetButtonIconName(int index)
    {
        if(index == 0)
            return "Без изображения";

        var option = ButtonIconDefinitions.FirstOrDefault(x => x.Index == index);
        return option.Index == 0 ? $"Неизвестная иконка ({index})" : option.Name;
    }

    /// <summary>Находит элемент ComboBox по протокольному индексу.</summary>
    private ComboBoxItem? FindButtonIconSelectorItem(int index) =>
        _buttonIconSelector.Items
            .OfType<ComboBoxItem>()
            .FirstOrDefault(item => item.Tag is int itemIndex && itemIndex == index);

    private void EnsureButtonIconSelectorItem(int index)
    {
        if(FindButtonIconSelectorItem(index) != null)
            return;

        AddButtonIconSelectorItem(index, $"Неизвестная иконка ({index})", null);
    }

    /// <summary>
    /// Создаёт редактор кнопок цветного ПУ: слева область экрана 800×490,
    /// справа поля выбранной кнопки. Координаты считаются от левого верхнего угла.
    /// </summary>
    private Control BuildButtonsTab()
    {
        var pageRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        pageRow.Children.Add(new TextBlock
        {
            Text = "Страница:",
            VerticalAlignment = VerticalAlignment.Center
        });
        pageRow.Children.Add(_udCanvasPage);
        pageRow.Children.Add(new TextBlock
        {
            Text = "Размещение:",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        });
        pageRow.Children.Add(_buttonLayoutMode);

        var canvasFrame = new Border
        {
            Width = ButtonCanvasWidth + 2,
            Height = ButtonCanvasHeight + 2,
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Gray,
            Background = Brushes.White,
            Child = _buttonCanvas
        };

        var previewPanel = new StackPanel
        {
            Spacing = 8,
            Children = { pageRow, canvasFrame }
        };

        var fields = new Grid
        {
            // Более широкая колонка подписей не даёт полям NumericUpDown
            // заходить на текст справа.
            ColumnDefinitions = new ColumnDefinitions("135,185"),
            ColumnSpacing = 10,
            RowSpacing = 9
        };

        void AddField(string caption, Control editor)
        {
            int row = fields.RowDefinitions.Count;
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var label = new TextBlock
            {
                Text = caption,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid.SetRow(label, row);
            Grid.SetColumn(label, 0);
            Grid.SetRow(editor, row);
            Grid.SetColumn(editor, 1);

            fields.Children.Add(label);
            fields.Children.Add(editor);
        }

        AddField("Выбор кнопки", _buttonSelector);
        AddField("Страница", _udButtonPage);
        AddField("Локальный канал", _udButtonChannel);
        AddField("X от левого края", _udButtonX);
        AddField("Y от верхнего края", _udButtonY);
        BuildButtonIconSelectorItems();
        AddField("Иконка", _buttonIconSelector);
        AddField("Цвет", _udButtonColor);

        var actionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8
        };
        actionRow.Children.Add(_addButton);
        actionRow.Children.Add(_removeButton);

        var editorPanel = new StackPanel
        {
            Width = 340,
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "Настройка кнопки",
                    FontSize = 16,
                    FontWeight = FontWeight.SemiBold
                },
                _buttonEditorTitle,
                actionRow,
                fields
            }
        };

        var layout = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,340"),
            ColumnSpacing = 18,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { previewPanel, editorPanel }
        };
        Grid.SetColumn(previewPanel, 0);
        Grid.SetColumn(editorPanel, 1);

        _buttonCanvas.PointerMoved += OnButtonCanvasPointerMoved;
        _buttonCanvas.PointerReleased += OnButtonCanvasPointerReleased;

        _udCanvasPage.ValueChanged += (_, _) =>
        {
            if(_syncingButtonEditor)
                return;

            if(_selectedButton != null &&
               _selectedButton.Page != (int)(_udCanvasPage.Value ?? 1))
            {
                _selectedButton = null;
                UpdateButtonEditor();
            }

            RefreshButtonCanvas();
        };

        _buttonLayoutMode.SelectionChanged += (_, _) =>
        {
            if(_buttonLayoutMode.SelectedIndex >= 0)
                ChangeButtonLayoutMode(_buttonLayoutMode.SelectedIndex == 1);
        };

        _buttonSelector.SelectionChanged += (_, _) =>
        {
            if(_syncingButtonEditor ||
               _buttonSelector.SelectedItem is not LiveControlButtonCfg selected)
                return;

            _selectedButton = selected;
            UpdateButtonEditor();
            RefreshButtonCanvas();
        };

        _udButtonPage.ValueChanged += (_, _) => UpdateSelectedButtonFromEditor();
        _udButtonChannel.ValueChanged += (_, _) => UpdateSelectedButtonFromEditor();
        _udButtonX.ValueChanged += (_, _) => UpdateSelectedButtonFromEditor();
        _udButtonY.ValueChanged += (_, _) => UpdateSelectedButtonFromEditor();
        _buttonIconSelector.SelectionChanged += (_, _) =>
        {
            if(_syncingButtonEditor || _selectedButton == null ||
               _buttonIconSelector.SelectedItem is not ComboBoxItem selectedItem ||
               selectedItem.Tag is not int iconIndex)
                return;

            _selectedButton.Icon = iconIndex;
            RefreshButtonCanvas();
            lStatus.Text = $"Кнопка №{_selectedButton.Local}: иконка — {GetButtonIconName(iconIndex)}.";
        };
        _udButtonColor.ValueChanged += (_, _) => UpdateSelectedButtonFromEditor();

        _addButton.Click += (_, _) => AddButton();
        _removeButton.Click += (_, _) => RemoveSelectedButton();

        return layout;
    }

    /// <summary>Обновляет редактор справа после выбора кнопки.</summary>
    private void UpdateButtonEditor()
    {
        _syncingButtonEditor = true;

        try
        {
            bool hasSelection = _selectedButton != null;

            _buttonSelector.ItemsSource = _buttonItems;
            _buttonSelector.SelectedItem = _selectedButton;
            _buttonSelector.IsEnabled = _buttonItems.Count > 0;

            _buttonEditorTitle.Text = hasSelection
                ? $"Кнопка №{_selectedButton!.Local}"
                : "Кнопка не выбрана";

            _removeButton.IsEnabled = hasSelection;
            _udButtonPage.IsEnabled = hasSelection;
            _udButtonChannel.IsEnabled = hasSelection;
            _udButtonX.IsEnabled = hasSelection && !_gridLayoutEnabled;
            _udButtonY.IsEnabled = hasSelection && !_gridLayoutEnabled;
            _buttonIconSelector.IsEnabled = hasSelection;
            _udButtonColor.IsEnabled = hasSelection;

            if(_selectedButton != null)
            {
                SetUpDown(_udButtonPage, _selectedButton.Page);
                SetUpDown(_udButtonChannel, _selectedButton.LocalChannel);
                SetUpDown(_udButtonX, _selectedButton.PosX);
                SetUpDown(_udButtonY, _selectedButton.PosY);
                EnsureButtonIconSelectorItem(_selectedButton.Icon);
                _buttonIconSelector.SelectedItem = FindButtonIconSelectorItem(_selectedButton.Icon);
                SetUpDown(_udButtonColor, _selectedButton.Color);
            }

            int currentPage = (int)(_udCanvasPage.Value ?? 1);
            bool hasGridSpace = !_gridLayoutEnabled ||
                _buttonItems.Count(button => button.Page == currentPage) < ButtonGridCapacity;
            _addButton.IsEnabled =
                _buttonItems.Count < LiveConfigDefaults.ControlButtons && hasGridSpace;
        }
        finally
        {
            _syncingButtonEditor = false;
        }

        UpdateButtonVisualSelection();
    }

    /// <summary>Переносит значения полей редактора в выбранную кнопку.</summary>
    private void UpdateSelectedButtonFromEditor()
    {
        if(_syncingButtonEditor || _selectedButton == null)
            return;

        _selectedButton.Page = (int)(_udButtonPage.Value ?? 1);
        _selectedButton.LocalChannel = (int)(_udButtonChannel.Value ?? 0);

        if(!_gridLayoutEnabled)
        {
            _selectedButton.PosX = (int)(_udButtonX.Value ?? 0);
            _selectedButton.PosY = (int)(_udButtonY.Value ?? 0);
        }
        _selectedButton.Color = (int)(_udButtonColor.Value ?? 0);

        _syncingButtonEditor = true;
        try
        {
            SetUpDown(_udCanvasPage, _selectedButton.Page);
        }
        finally
        {
            _syncingButtonEditor = false;
        }

        RefreshButtonCanvas();
        lStatus.Text = $"Кнопка №{_selectedButton.Local}: страница {_selectedButton.Page}, X={_selectedButton.PosX}, Y={_selectedButton.PosY}";
    }

    /// <summary>Добавляет новую кнопку на текущую страницу.</summary>
    private void AddButton()
    {
        if(_buttonItems.Count >= LiveConfigDefaults.ControlButtons)
        {
            lStatus.Text = $"Достигнут предел: {LiveConfigDefaults.ControlButtons} кнопок.";
            return;
        }

        int local = Enumerable.Range(1, LiveConfigDefaults.ControlButtons)
            .FirstOrDefault(candidate => _buttonItems.All(button => button.Local != candidate));

        if(local == 0)
            return;

        int page = (int)(_udCanvasPage.Value ?? 1);
        int pageButtonCount = _buttonItems.Count(button => button.Page == page);

        if(_gridLayoutEnabled && pageButtonCount >= ButtonGridCapacity)
        {
            lStatus.Text = "В сетке 6 × 4 на одной странице можно разместить не более 24 кнопок.";
            return;
        }

        int column = pageButtonCount % 8;
        int row = pageButtonCount / 8;

        var button = new LiveControlButtonCfg
        {
            Local = local,
            Page = page,
            LocalChannel = Channels.Items.FirstOrDefault(channel => channel.Index != 0)?.Local
                ?? Channels.Items.FirstOrDefault()?.Local
                ?? 0,
            PosX = Math.Min(12 + column * 135, (int)(ButtonCanvasWidth - ButtonVisualWidth)),
            PosY = Math.Min(12 + row * 120, (int)(ButtonCanvasHeight - ButtonVisualHeight)),
            Icon = 0,
            Color = 0
        };

        _buttonItems.Add(button);
        if(_gridLayoutEnabled)
            _freeButtonPositions[button.Local] = (button.PosX, button.PosY);

        _selectedButton = button;

        UpdateButtonEditor();
        RefreshButtonCanvas();

        lStatus.Text = _gridLayoutEnabled
            ? $"Кнопка №{button.Local} добавлена в сетку."
            : $"Добавлена кнопка №{button.Local}. Перетащите её в нужное место.";
    }

    /// <summary>Удаляет выбранную кнопку из конфигурации.</summary>
    private void RemoveSelectedButton()
    {
        if(_selectedButton == null)
            return;

        int local = _selectedButton.Local;
        _buttonItems.Remove(_selectedButton);
        _freeButtonPositions.Remove(local);
        _selectedButton = null;

        UpdateButtonEditor();
        RefreshButtonCanvas();

        lStatus.Text = $"Кнопка №{local} удалена.";
    }

    /// <summary>
    /// Возвращает ADL-индекс канала, назначенного кнопке.
    /// LocalChannel указывает на локальный канал ПУ, а его Index содержит ADL-индекс.
    /// </summary>
    private int GetButtonAdlIndex(LiveControlButtonCfg button)
    {
        return Channels.Items
            .FirstOrDefault(channel => channel.Local == button.LocalChannel)
            ?.Index ?? 0;
    }

    /// <summary>
    /// Кнопка считается настроенной только при наличии локального канала
    /// с ненулевым ADL-индексом.
    /// </summary>
    private bool IsButtonConfigured(LiveControlButtonCfg button) =>
        GetButtonAdlIndex(button) != 0;

    /// <summary>Перерисовывает настроенные кнопки выбранной страницы.</summary>
    private void RefreshButtonCanvas()
    {
        _buttonCanvas.Children.Clear();
        _buttonVisuals.Clear();

        if(_gridLayoutEnabled)
            EnsureGridPositionsForAllPages();

        int page = (int)(_udCanvasPage.Value ?? 1);
        var pageButtons = _buttonItems
            .Where(button => button.Page == page && IsButtonConfigured(button))
            .OrderBy(button => button.Local)
            .ToList();

        if(_gridLayoutEnabled)
        {
            AddGridGuides();

            if(pageButtons.Count > ButtonGridCapacity)
            {
                pageButtons = pageButtons.Take(ButtonGridCapacity).ToList();
                lStatus.Text = "В сетке 6 × 4 отображаются первые 24 настроенные кнопки страницы.";
            }
        }

        foreach(var button in pageButtons)
        {
            // PosX/PosY — координаты левого верхнего угла визуального элемента.
            button.PosX = Math.Clamp(button.PosX, 0, (int)(ButtonCanvasWidth - ButtonVisualWidth));
            button.PosY = Math.Clamp(button.PosY, 0, (int)(ButtonCanvasHeight - ButtonVisualHeight));

            var channel = Channels.Items.FirstOrDefault(
                item => item.Local == button.LocalChannel);

            int adlpIndex = channel?.Index ?? 0;
            string labelText = $"Кнопка {button.Local}\nКанал: {adlpIndex}";

            var label = new TextBlock
            {
                Text = labelText,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = Avalonia.Media.TextAlignment.Center,
                FontSize = 12
            };

            var buttonContent = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 2
            };

            if(GetButtonIconBitmap(button.Icon) is { } iconBitmap)
            {
                buttonContent.Children.Add(new Image
                {
                    Source = iconBitmap,
                    Width = 46,
                    Height = 46,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }

            buttonContent.Children.Add(label);

            var visual = new Border
            {
                Width = ButtonVisualWidth,
                Height = ButtonVisualHeight,
                Padding = new Thickness(4),
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(button == _selectedButton ? 2 : 1),
                BorderBrush = button == _selectedButton ? Brushes.DodgerBlue : Brushes.Gray,
                Background = button == _selectedButton ? Brushes.LightBlue : Brushes.LightGray,
                Child = buttonContent
            };

            visual.PointerPressed += (_, e) => BeginButtonDrag(button, visual, e);

            Canvas.SetLeft(visual, button.PosX);
            Canvas.SetTop(visual, button.PosY);

            _buttonCanvas.Children.Add(visual);
            _buttonVisuals[button.Local] = visual;
        }

        if(_selectedButton != null && _selectedButton.Page == page && _gridLayoutEnabled)
        {
            _syncingButtonEditor = true;
            try
            {
                SetUpDown(_udButtonX, _selectedButton.PosX);
                SetUpDown(_udButtonY, _selectedButton.PosY);
            }
            finally
            {
                _syncingButtonEditor = false;
            }
        }

        bool hasGridSpace = !_gridLayoutEnabled ||
            _buttonItems.Count(button => button.Page == page) < ButtonGridCapacity;
        _addButton.IsEnabled =
            _buttonItems.Count < LiveConfigDefaults.ControlButtons && hasGridSpace;
    }

    /// <summary>Переключает свободное размещение и фиксированную сетку 6×4.</summary>
    private void ChangeButtonLayoutMode(bool useGrid)
    {
        if(_gridLayoutEnabled == useGrid)
            return;

        if(useGrid)
        {
            _freeButtonPositions.Clear();
            foreach(var button in _buttonItems)
                _freeButtonPositions[button.Local] = (button.PosX, button.PosY);

            _gridLayoutEnabled = true;
            ApplyGridPositionsForAllPages();
            lStatus.Text = "Включена сетка 6 × 4. Перетаскивайте кнопки между ячейками — они будут привязываться к сетке.";
        }
        else
        {
            _gridLayoutEnabled = false;
            foreach(var button in _buttonItems)
            {
                if(_freeButtonPositions.TryGetValue(button.Local, out var position))
                {
                    button.PosX = position.X;
                    button.PosY = position.Y;
                }
            }

            _freeButtonPositions.Clear();
            lStatus.Text = "Включено свободное перемещение кнопок.";
        }

        _draggingButton = null;
        _draggingVisual = null;

        RefreshButtonCanvas();
        UpdateButtonEditor();
    }

    /// <summary>Рассчитывает координаты ячейки сетки по её порядковому номеру.</summary>
    private static (int X, int Y) GetButtonGridPosition(int index)
    {
        int column = index % ButtonGridColumns;
        int row = index / ButtonGridColumns;

        double cellWidth = ButtonCanvasWidth / ButtonGridColumns;
        double cellHeight = ButtonCanvasHeight / ButtonGridRows;

        int x = (int)Math.Round(column * cellWidth + (cellWidth - ButtonVisualWidth) / 2);
        int y = (int)Math.Round(row * cellHeight + (cellHeight - ButtonVisualHeight) / 2);

        return (x, y);
    }

    /// <summary>Расставляет настроенные кнопки всех страниц по ячейкам сетки 6×4.</summary>
    private void ApplyGridPositionsForAllPages()
    {
        foreach(var page in _buttonItems
            .Where(IsButtonConfigured)
            .GroupBy(button => button.Page))
        {
            int index = 0;
            foreach(var button in page.OrderBy(button => button.Local).Take(ButtonGridCapacity))
            {
                var position = GetButtonGridPosition(index++);
                button.PosX = position.X;
                button.PosY = position.Y;
            }
        }
    }

    /// <summary>
    /// Возвращает номер ячейки, если координаты соответствуют её фиксированному положению.
    /// Иначе возвращает -1.
    /// </summary>
    private static int GetGridCellIndexFromCoordinates(int x, int y)
    {
        for(int index = 0; index < ButtonGridCapacity; index++)
        {
            var expected = GetButtonGridPosition(index);
            if(Math.Abs(x - expected.X) <= 3 && Math.Abs(y - expected.Y) <= 3)
                return index;
        }

        return -1;
    }

    /// <summary>Определяет ячейку по центру перемещаемой кнопки.</summary>
    private static int GetGridCellIndexAtButtonPosition(int x, int y)
    {
        double cellWidth = ButtonCanvasWidth / ButtonGridColumns;
        double cellHeight = ButtonCanvasHeight / ButtonGridRows;

        int column = Math.Clamp(
            (int)Math.Floor((x + ButtonVisualWidth / 2) / cellWidth),
            0,
            ButtonGridColumns - 1);

        int row = Math.Clamp(
            (int)Math.Floor((y + ButtonVisualHeight / 2) / cellHeight),
            0,
            ButtonGridRows - 1);

        return row * ButtonGridColumns + column;
    }

    /// <summary>
    /// Проверяет размещение кнопок по ячейкам и назначает свободные ячейки
    /// новым или ранее не размещённым настроенным кнопкам.
    /// </summary>
    private void EnsureGridPositionsForAllPages()
    {
        foreach(var page in _buttonItems
            .Where(IsButtonConfigured)
            .GroupBy(button => button.Page))
        {
            var occupied = new HashSet<int>();

            foreach(var button in page.OrderBy(button => button.Local))
            {
                int currentCell = GetGridCellIndexFromCoordinates(button.PosX, button.PosY);
                if(currentCell >= 0 && occupied.Add(currentCell))
                    continue;

                int freeCell = -1;
                for(int index = 0; index < ButtonGridCapacity; index++)
                {
                    if(!occupied.Contains(index))
                    {
                        freeCell = index;
                        break;
                    }
                }

                if(freeCell < 0)
                    continue;

                var position = GetButtonGridPosition(freeCell);
                button.PosX = position.X;
                button.PosY = position.Y;
                occupied.Add(freeCell);
            }
        }
    }

    /// <summary>Добавляет линии-разделители ячеек сетки на макет.</summary>
    private void AddGridGuides()
    {
        for(int column = 1; column < ButtonGridColumns; column++)
        {
            var line = new Border
            {
                Width = 1,
                Height = ButtonCanvasHeight,
                Background = Brushes.LightGray,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(line, column * ButtonCanvasWidth / ButtonGridColumns);
            Canvas.SetTop(line, 0);
            _buttonCanvas.Children.Add(line);
        }

        for(int row = 1; row < ButtonGridRows; row++)
        {
            var line = new Border
            {
                Width = ButtonCanvasWidth,
                Height = 1,
                Background = Brushes.LightGray,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(line, 0);
            Canvas.SetTop(line, row * ButtonCanvasHeight / ButtonGridRows);
            _buttonCanvas.Children.Add(line);
        }
    }

    /// <summary>Выбирает кнопку и начинает её перетаскивание.</summary>
    private void BeginButtonDrag(
        LiveControlButtonCfg button,
        Border visual,
        PointerPressedEventArgs e)
    {
        _selectedButton = button;
        _draggingButton = button;
        _draggingVisual = visual;
        _dragStartX = button.PosX;
        _dragStartY = button.PosY;
        _dragOffset = e.GetPosition(_buttonCanvas) - new Point(button.PosX, button.PosY);

        UpdateButtonEditor();
        _buttonCanvas.Focus();

        e.Pointer.Capture(_buttonCanvas);
        e.Handled = true;
    }

    /// <summary>Обновляет координаты кнопки при перетаскивании.</summary>
    private void OnButtonCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if(_draggingButton == null || _draggingVisual == null)
            return;

        Point point = e.GetPosition(_buttonCanvas);

        // PosX/PosY — координаты левого верхнего угла кнопки относительно области 800×490.
        int x = (int)Math.Round(point.X - _dragOffset.X);
        int y = (int)Math.Round(point.Y - _dragOffset.Y);

        x = Math.Clamp(x, 0, (int)(ButtonCanvasWidth - ButtonVisualWidth));
        y = Math.Clamp(y, 0, (int)(ButtonCanvasHeight - ButtonVisualHeight));

        _draggingButton.PosX = x;
        _draggingButton.PosY = y;

        Canvas.SetLeft(_draggingVisual, x);
        Canvas.SetTop(_draggingVisual, y);

        _syncingButtonEditor = true;
        try
        {
            SetUpDown(_udButtonX, x);
            SetUpDown(_udButtonY, y);
        }
        finally
        {
            _syncingButtonEditor = false;
        }
    }

    /// <summary>Завершает перетаскивание и при необходимости привязывает кнопку к ячейке сетки.</summary>
    private void OnButtonCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if(_draggingButton == null)
            return;

        var button = _draggingButton;
        int local = button.Local;

        if(_gridLayoutEnabled)
        {
            int sourceCell = GetGridCellIndexFromCoordinates(_dragStartX, _dragStartY);
            int targetCell = GetGridCellIndexAtButtonPosition(button.PosX, button.PosY);
            var targetPosition = GetButtonGridPosition(targetCell);

            var targetButton = _buttonItems.FirstOrDefault(candidate =>
                candidate != button &&
                candidate.Page == button.Page &&
                IsButtonConfigured(candidate) &&
                GetGridCellIndexFromCoordinates(candidate.PosX, candidate.PosY) == targetCell);

            if(targetButton != null && sourceCell >= 0)
            {
                var sourcePosition = GetButtonGridPosition(sourceCell);
                targetButton.PosX = sourcePosition.X;
                targetButton.PosY = sourcePosition.Y;
            }

            button.PosX = targetPosition.X;
            button.PosY = targetPosition.Y;
        }

        _draggingButton = null;
        _draggingVisual = null;

        e.Pointer.Capture(null);

        if(_gridLayoutEnabled)
        {
            RefreshButtonCanvas();
            UpdateButtonEditor();

            int cell = GetGridCellIndexFromCoordinates(button.PosX, button.PosY);
            int row = cell / ButtonGridColumns + 1;
            int column = cell % ButtonGridColumns + 1;
            lStatus.Text = $"Кнопка №{local} закреплена в ячейке {row}:{column}.";
        }
        else
        {
            lStatus.Text = $"Кнопка №{local} перемещена: X={button.PosX}, Y={button.PosY}.";
        }

        e.Handled = true;
    }

    /// <summary>Обновляет оформление выделенной кнопки.</summary>
    private void UpdateButtonVisualSelection()
    {
        foreach(var item in _buttonVisuals)
        {
            bool selected = _selectedButton?.Local == item.Key;
            item.Value.BorderBrush = selected ? Brushes.DodgerBlue : Brushes.Gray;
            item.Value.Background = selected ? Brushes.LightBlue : Brushes.LightGray;
            item.Value.BorderThickness = new Thickness(selected ? 2 : 1);
        }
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
            if(preset?.Control != null)
            {
                LoadConfig(preset.Control);
                lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
            }
            else
            {
                LoadConfig(LiveConfigDefaults.CreateControlDefault(block, IsColor));
            }
        }
        UpdatePresetButton();

        if(_identitySelector != null)
            _identityLoadTask = _identitySelector.LoadAsync(this);

        // При открытии редактора сначала показываем пресет/значения по умолчанию,
        // затем автоматически запрашиваем актуальную конфигурацию у устройства.
        if(HasDevice)
            _ = ReadAsync();
    }

    private void UpdateBaseChannel()
    {
        int block = (int)(udBlock.Value ?? 1);
        int baseCh = _offlineEditMode && Channels != null && Channels.Items.Count > 0
            ? Channels.Items.OrderBy(x => x.Local).First().Index
            : 1 + (block - 1) * LiveConfigDefaults.ChannelsPerBlock;
        lBaseChannel.Text = $"Блок {block}: базовый канал {baseCh}";
    }

    private static LiveControlChannelCfg CloneChannel(LiveControlChannelCfg c) => new()
    { Local = c.Local, Name = c.Name, Index = c.Index, Type = c.Type };

    private static LiveControlGroupCfg CloneGroup(LiveControlGroupCfg g) => new()
    { Local = g.Local, Index = g.Index, Channels = g.Channels?.ToList() ?? new List<int>() };

    private static LiveControlPictureCfg ClonePicture(LiveControlPictureCfg p) => new()
    { Local = p.Local, Name = p.Name };

    private static LiveControlButtonCfg CloneButton(LiveControlButtonCfg b) => new()
    { Local = b.Local, Page = b.Page, LocalChannel = b.LocalChannel, PosX = b.PosX, PosY = b.PosY, Icon = b.Icon, Color = b.Color };

    private static void SetUpDown(NumericUpDown ud, int value) =>
        ud.Value = Math.Max(ud.Minimum, Math.Min(ud.Maximum, value));

    private void LoadConfig(LiveControlConfig cfg)
    {
        SetGrids(
            cfg.Channels.OrderBy(c => c.Local).Select(CloneChannel).ToList(),
            cfg.Groups.OrderBy(g => g.Local).Select(CloneGroup).ToList(),
            cfg.Pictures.OrderBy(p => p.Local).Select(ClonePicture).ToList(),
            IsColor ? cfg.Buttons.OrderBy(b => b.Local).Select(CloneButton).ToList() : new());

        udBlock.Value = Math.Max(udBlock.Minimum, Math.Min(udBlock.Maximum, cfg.Block));
        SetUpDown(udPriority, cfg.Priority);
        SetUpDown(udPicSwitch, cfg.PictureSwitchTime);
        SetUpDown(udPageCount, cfg.PageCount);
        chkSwapX.IsChecked = cfg.SwapX != 0;
        chkSwapY.IsChecked = cfg.SwapY != 0;
        SetUpDown(udBrightness, cfg.Brightness);
        SetUpDown(udBrightnessSleep, cfg.BrightnessSleep);
        SetUpDown(udSleepTimeout, cfg.SleepTimeout);

        UpdateBaseChannel();
        lStatus.Text = $"Загружено: {Channels.Items.Count} каналов, {Groups.Items.Count} групп, {Pictures.Items.Count} картин" +
                       (IsColor ? $", {_buttonItems.Count} кнопок" : "");
    }

    private LiveControlConfig BuildConfig()
    {
        Channels.Commit(); Groups.Commit(); Pictures.Commit();

        return new LiveControlConfig
        {
            Block = (int)(udBlock.Value ?? 1),
            Priority = (int)(udPriority.Value ?? 0),
            PictureSwitchTime = (int)(udPicSwitch.Value ?? 0),
            PageCount = (int)(udPageCount.Value ?? 1),
            SwapX = chkSwapX.IsChecked == true ? 1 : 0,
            SwapY = chkSwapY.IsChecked == true ? 1 : 0,
            Brightness = (int)(udBrightness.Value ?? 0),
            BrightnessSleep = (int)(udBrightnessSleep.Value ?? 0),
            SleepTimeout = (int)(udSleepTimeout.Value ?? 0),
            Channels = Channels.Items.Select(CloneChannel).ToList(),
            Groups = Groups.Items.Select(CloneGroup).ToList(),
            Pictures = Pictures.Items.Select(ClonePicture).ToList(),
            Buttons = _buttonItems.Select(CloneButton).ToList()
        };
    }

    private void SetBusy(bool busy, string text)
    {
        lStatus.Text = text;

        miRead.IsEnabled = !busy && HasDevice;
        miDefault.IsEnabled = !busy;
        miOpenFile.IsEnabled = !busy;
        miWrite.IsEnabled = !busy && HasDevice;
        miSavePreset.IsEnabled = !busy;
        miLoadPreset.IsEnabled = !busy && Store?.GetCurrentPreset(DbKey)?.Control != null;
        miSaveFile.IsEnabled = !busy;
    }

    private void UpdatePresetButton()
    {
        string? current = Store?.GetCurrentPreset(DbKey)?.PresetName;

        miLoadPreset.IsEnabled = !string.IsNullOrEmpty(current);
        miLoadPreset.Header = current != null
            ? $"Загрузить текущий пресет: {current}"
            : "Загрузить текущий пресет";
    }

    private async Task ReadAsync()
    {
        if(!HasDevice) { await Info("Нет устройства."); return; }

        SetBusy(true, $"Чтение с устройства {Device!.Endpoint}…");
        bool sent = Svc.ReadControlConfig(Device, (dev, cfg, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(_closed) return;
                SetBusy(false, ok
                    ? "Конфигурация прочитана с устройства"
                    : "Не удалось прочитать конфигурацию с устройства (таймаут).");
                if(ok) LoadConfig(cfg);
            }));
        if(!sent)
        {
            SetBusy(false, "Не удалось отправить запрос.");
            await Info("Не удалось отправить запрос.");
        }
    }

    private async Task WriteAsync()
    {
        if(!HasDevice) { await Info("Нет устройства."); return; }

        var cfg = BuildConfig();
        SetBusy(true, $"Запись на устройство {Device!.Endpoint}…");
        bool sent = Svc.WriteControlConfig(Device, cfg, (dev, ok) =>
            Dispatcher.UIThread.Post(() =>
            {
                if(_closed) return;
                SetBusy(false, ok
                    ? "Конфигурация записана на устройство"
                    : "Не удалось записать конфигурацию (таймаут).");
            }));
        if(!sent)
        {
            SetBusy(false, "Не удалось отправить запрос.");
            await Info("Не удалось отправить запрос.");
        }
    }

    private async Task OpenFileAsync()
    {
        var file = await FileDialogs.OpenFile(this, "Открыть конфигурацию", FileDialogs.Json, FileDialogs.All);
        if(file == null) return;

        try
        {
            var cfg = JsonSerializer.Deserialize<LiveControlConfig>(await FileDialogs.ReadAllText(file));
            if(cfg == null) throw new Exception("Пустой файл.");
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
        var file = await FileDialogs.SaveFile(this, "Сохранить конфигурацию", "pu-config.json", "json", FileDialogs.Json);
        if(file == null) return;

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

    private async Task LoadPresetAsync()
    {
        var preset = Store?.GetCurrentPreset(DbKey);
        if(preset?.Control == null)
        {
            await Info("Нет текущего пресета для этого устройства.");
            return;
        }
        LoadConfig(preset.Control);
        lStatus.Text = "Загружен текущий пресет «" + preset.PresetName + "»";
    }

    private async Task SavePresetAsync()
    {
        if(Store == null) return;

        string? name = await Dialogs.Prompt(this, "Имя пресета",
            Store.GetCurrentPreset(DbKey)?.PresetName ?? $"Конфигурация {Device?.Name ?? "ПУ"} блок {(int)(udBlock.Value ?? 1)}");
        if(name == null) return;
        name = name.Trim();
        if(name.Length == 0) return;

        var existing = Store.GetCurrentPreset(DbKey)
                       ?? Store.GetPresets(DbKey).FirstOrDefault(p => p.PresetName == name);

        var preset = new DeviceConfigPreset
        {
            Id = existing?.Id ?? Guid.NewGuid(),
            DeviceUuid = DbKey,
            DeviceType = IsColor ? LiveDeviceTypes.ControlPanel : LiveDeviceTypes.Control,
            DeviceName = Device?.Name ?? "ПУ",
            PresetName = name,
            Block = (int)(udBlock.Value ?? 1),
            IsCurrent = true,
            Control = BuildConfig()
        };
        Store.AddOrUpdatePreset(preset);
        Store.SetCurrent(DbKey, preset.Id);
        Store.Save();

        UpdatePresetButton();
        lStatus.Text = "Пресет «" + name + "» сохранён в базе " + Store.Location;
    }
}
