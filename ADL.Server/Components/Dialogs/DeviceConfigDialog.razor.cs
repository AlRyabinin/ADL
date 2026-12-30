using ADL.Server.Authorization;
using ADL.Server.Services;
using AdlpLib.Configuration.Application;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using System.Globalization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using MudBlazor;
using System.Text;

namespace ADL.Server.Components.Dialogs;

/// <summary>
/// Диалог просмотра, изменения, импорта и записи конфигурации устройства.
/// </summary>
public partial class DeviceConfigDialog
{
    private const long MaxImportSize = 5 * 1024 * 1024;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter]
    public DeviceSnapshot Device { get; set; } = default!;

    private LiveExecConfig? _exec;
    private LiveControlConfig? _control;
    private NetGateConfigDto? _netGate;

    private DeviceParameters _deviceParameters = new();

    /// <summary>
    /// Репозиторий сохранения идентификаторов устройства в БД.
    /// </summary>
    [Inject]
    private DeviceConfigRepository ConfigRepository { get; set; } = default!;

    private bool _loading = true;
    private bool _saving;
    private bool _importing;

    private bool _parametersLoading;
    private bool _parametersSaving;
    private bool _firmwareRequesting;

    private bool _canEditConfig;
    private bool _canWriteConfig;
    private bool _canImportConfig;

    private string? _error;
    private string? _parametersError;
    private string? _importError;
    private string? _importInfo;
    private string? _dimmerActionInfo;

    private const double ButtonCanvasWidth = 800;
    private const double ButtonCanvasHeight = 490;
    private const double ButtonVisualWidth = 120;
    private const double ButtonVisualHeight = 110;
    private const int ButtonGridColumns = 6;
    private const int ButtonGridRows = 4;
    private const int ButtonGridCapacity = ButtonGridColumns * ButtonGridRows;
    private const int MaxButtonPages = 4;
    private const int MaxButtons = 96;

    private static readonly (int Index, string Name, string FileName)[] ButtonIconDefinitions =
    {
        (1, "Переключатель", "01_switch_power.svg"),
        (2, "Солнце", "02_sun.svg"),
        (3, "Лампочка", "03_bulb.svg"),
        (4, "Прожектор", "04_spotlight.svg"),
        (5, "Шары", "05_balls.svg"),
        (6, "Люстра", "06_chandelier.svg")
    };

    private static readonly string[] ButtonBorderColors =
    {
        "#E60505", // Красный
        "#D49F00", // Оранжевый
        "#FF00EE", // Пурпурный
        "#8000FF", // Фиолетовый
        "#00D2E0"  // Голубой
    };

    private ElementReference _buttonCanvasElement;
    private LiveControlButtonCfg? _selectedButton;
    private LiveControlButtonCfg? _draggingButton;
    private int _canvasPage = 1;
    private double _dragOffsetX;
    private double _dragOffsetY;
    private double _canvasScaleX = 1;
    private double _canvasScaleY = 1;
    private bool _pointerCaptureActive;
    private int _dragStartX;
    private int _dragStartY;
    private bool _gridLayoutEnabled;
    private readonly Dictionary<int, (int X, int Y)> _freeButtonPositions = new();

    private sealed class CanvasPoint
    {
        public CanvasPoint()
        {
        }

        public double X { get; set; }
        public double Y { get; set; }
        public double ScaleX { get; set; }
        public double ScaleY { get; set; }
    }

    /// <summary>
    /// Первоначальное чтение конфигурации и определение разрешений.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        try
        {
            _canEditConfig = await PermissionGate.IsAllowedAsync(
                AdlPermissions.ConfigEdit);

            _canWriteConfig = await PermissionGate.IsAllowedAsync(
                AdlPermissions.ConfigWriteDevice);

            _canImportConfig =
                _canEditConfig &&
                await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigImport);

            if(!await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigView))
            {
                _error = "Недостаточно прав для чтения конфигурации.";
                return;
            }

            var type = Device.Type ?? string.Empty;

            var normalizedType =
                DeviceConfigFileService.NormalizeDeviceType(type);

            var supportsLiveConfiguration =
                normalizedType is "IKB" or "DIM220" or "DIMCABINET" or "EXEC" or
                    "PU" or "PU6" or "PUBW" or "NETGATE";

            // Сначала читаем общие параметры устройства (IP, MASK, GATEWAY,
            // MAC, UUID и SID), затем — профиль конкретного типа.
            if(supportsLiveConfiguration)
                await ReadDeviceParameters();

            if(normalizedType is "IKB" or "DIM220" or "DIMCABINET" or "EXEC")
            {
                var result = await Runtime.ReadExecConfigAsync(
                    Device.Address,
                    Device.Port,
                    Device.Channels > 0
                        ? Device.Channels
                        : LiveConfigDefaults.ChannelsPerBlock,
                    2,
                    useDim220Profile: normalizedType == "DIM220");

                _exec = result.Config;
                _error = result.Error;
            }
            else if(normalizedType is "PU" or "PU6" or "PUBW")
            {
                var result = await Runtime.ReadControlConfigAsync(
                    Device.Address,
                    Device.Port);

                _control = result.Config;
                InitializeButtonEditorState();
                _error = result.Error;
            }
            else if(normalizedType == "NETGATE")
            {
                _error =
                    "NETGATE поддерживает импорт из файла, " +
                    "но сетевое чтение конфигурации пока не подключено.";
            }
            else
            {
                _error =
                    $"Тип устройства «{type}» пока не поддерживается.";
            }

        }
        catch(Exception ex)
        {
            _error = ex.GetBaseException().Message;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>
    /// Чтение общих параметров устройства.
    /// </summary>
    private async Task ReadDeviceParameters()
    {
        _parametersLoading = true;
        _parametersError = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigView))
            {
                _parametersError =
                    "Недостаточно прав для чтения параметров.";

                return;
            }

            var result = await Runtime.ReadDeviceParametersAsync(
                Device.Address,
                Device.Port);

            if(result.Parameters != null)
                _deviceParameters = result.Parameters;

            _parametersError = result.Error;
        }
        catch(Exception ex)
        {
            _parametersError = ex.GetBaseException().Message;
        }
        finally
        {
            _parametersLoading = false;
        }
    }

    /// <summary>Подготавливает состояние графического редактора после чтения или импорта ПУ.</summary>
    private void InitializeButtonEditorState()
    {
        if(_control is null)
            return;

        _control.Buttons ??= new List<LiveControlButtonCfg>();
        _control.Channels ??= new List<LiveControlChannelCfg>();

        foreach(var button in _control.Buttons)
        {
            button.Page = Math.Clamp(button.Page, 1, MaxButtonPages);
            button.PosX = Math.Clamp(button.PosX, 0, (int)(ButtonCanvasWidth - ButtonVisualWidth));
            button.PosY = Math.Clamp(button.PosY, 0, (int)(ButtonCanvasHeight - ButtonVisualHeight));
        }

        int highestButtonPage = _control.Buttons
            .Select(button => button.Page)
            .DefaultIfEmpty(1)
            .Max();

        _control.PageCount = Math.Clamp(
            Math.Max(_control.PageCount, highestButtonPage),
            1,
            MaxButtonPages);

        _canvasPage = _control.Buttons
            .Select(button => button.Page)
            .DefaultIfEmpty(1)
            .Min();

        _selectedButton = null;
        _draggingButton = null;
        _gridLayoutEnabled = false;
        _freeButtonPositions.Clear();
    }

    /// <summary>Возвращает кнопки выбранной страницы в порядке локальных номеров.</summary>
    private IEnumerable<LiveControlButtonCfg> GetVisibleButtons()
    {
        if(_control?.Buttons is null)
            return Enumerable.Empty<LiveControlButtonCfg>();

        var buttons = _control.Buttons
            .Where(button => button.Page == _canvasPage)
            .OrderBy(button => button.Local);

        return _gridLayoutEnabled
            ? buttons.Take(ButtonGridCapacity)
            : buttons;
    }

    /// <summary>Возвращает путь к SVG-иконке для веб-предпросмотра.</summary>
    private static string? GetButtonIconPath(int icon)
    {
        var item = ButtonIconDefinitions.FirstOrDefault(option => option.Index == icon);
        return item.Index == 0
            ? null
            : $"/button-icons/{item.FileName}";
    }

    private static string GetButtonIconName(int icon)
    {
        if(icon == 0)
            return "Без изображения";

        var item = ButtonIconDefinitions.FirstOrDefault(option => option.Index == icon);
        return item.Index == 0 ? $"Неизвестная иконка ({icon})" : item.Name;
    }

    private static string GetButtonBorderColor(int color) =>
        color >= 0 && color < ButtonBorderColors.Length
            ? ButtonBorderColors[color]
            : "#808080";

    private static string GetButtonColorName(int color) => color switch
    {
        0 => "Красный",
        1 => "Оранжевый",
        2 => "Пурпурный",
        3 => "Фиолетовый",
        4 => "Голубой",
        _ => $"Неизвестный цвет ({color})"
    };

    /// <summary>Формирует позиционирование кнопки на холсте с учётом его адаптивного размера.</summary>
    private string GetButtonVisualStyle(LiveControlButtonCfg button)
    {
        double left = Math.Clamp(button.PosX, 0, (int)(ButtonCanvasWidth - ButtonVisualWidth)) / 8.0;
        double top = Math.Clamp(button.PosY, 0, (int)(ButtonCanvasHeight - ButtonVisualHeight)) / 4.9;
        string borderColor = GetButtonBorderColor(button.Color);

        return FormattableString.Invariant(
            $"left:{left:0.###}%;top:{top:0.###}%;border-color:{borderColor};");
    }

    private int GetButtonAdlIndex(LiveControlButtonCfg button) =>
        _control?.Channels?
            .FirstOrDefault(channel => channel.Local == button.LocalChannel)
            ?.Index ?? 0;

    private string GetButtonPreviewLabel(LiveControlButtonCfg button) =>
        $"Кнопка {button.Local} | Канал: {GetButtonAdlIndex(button)}";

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

    private static int GetGridCellIndexFromCoordinates(int x, int y)
    {
        for(int index = 0; index < ButtonGridCapacity; index++)
        {
            var position = GetButtonGridPosition(index);
            if(Math.Abs(x - position.X) <= 3 && Math.Abs(y - position.Y) <= 3)
                return index;
        }

        return -1;
    }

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

    /// <summary>Восстанавливает или назначает положения кнопкам всех страниц при включении сетки.</summary>
    private void EnsureGridPositionsForAllPages()
    {
        if(_control?.Buttons is null)
            return;

        foreach(var page in _control.Buttons.GroupBy(button => button.Page))
        {
            var occupied = new HashSet<int>();

            foreach(var button in page.OrderBy(button => button.Local).Take(ButtonGridCapacity))
            {
                int currentCell = GetGridCellIndexFromCoordinates(button.PosX, button.PosY);
                if(currentCell >= 0 && occupied.Add(currentCell))
                    continue;

                int freeCell = Enumerable.Range(0, ButtonGridCapacity)
                    .FirstOrDefault(index => !occupied.Contains(index), -1);

                if(freeCell < 0)
                    continue;

                var position = GetButtonGridPosition(freeCell);
                button.PosX = position.X;
                button.PosY = position.Y;
                occupied.Add(freeCell);
            }
        }
    }

    private void ApplyGridPositionsForAllPages()
    {
        if(_control?.Buttons is null)
            return;

        foreach(var page in _control.Buttons.GroupBy(button => button.Page))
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

    private Task ChangeButtonLayoutMode(bool useGrid)
    {
        if(_control?.Buttons is null || _gridLayoutEnabled == useGrid)
            return Task.CompletedTask;

        if(useGrid)
        {
            _freeButtonPositions.Clear();
            foreach(var button in _control.Buttons)
                _freeButtonPositions[button.Local] = (button.PosX, button.PosY);

            _gridLayoutEnabled = true;
            EnsureGridPositionsForAllPages();
            ApplyGridPositionsForAllPages();
        }
        else
        {
            _gridLayoutEnabled = false;
            foreach(var button in _control.Buttons)
            {
                if(_freeButtonPositions.TryGetValue(button.Local, out var position))
                {
                    button.PosX = position.X;
                    button.PosY = position.Y;
                }
            }

            _freeButtonPositions.Clear();
        }

        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task ChangeCanvasPage(int page)
    {
        _canvasPage = Math.Clamp(page, 1, MaxButtonPages);
        _selectedButton = null;
        return Task.CompletedTask;
    }

    private Task ChangeSelectedButtonPage(int page)
    {
        if(_selectedButton is null || _control is null)
            return Task.CompletedTask;

        int targetPage = Math.Clamp(page, 1, MaxButtonPages);
        if(_gridLayoutEnabled &&
           _selectedButton.Page != targetPage &&
           _control.Buttons.Count(button => button.Page == targetPage) >= ButtonGridCapacity)
        {
            _error = "На целевой странице уже заняты все 24 ячейки сетки.";
            return Task.CompletedTask;
        }

        _selectedButton.Page = targetPage;
        _control.PageCount = Math.Max(_control.PageCount, _selectedButton.Page);
        _error = null;
        _canvasPage = _selectedButton.Page;

        if(_gridLayoutEnabled)
            ApplyGridPositionsForAllPages();

        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task ChangeSelectedButtonChannel(int localChannel)
    {
        if(_selectedButton is not null)
            _selectedButton.LocalChannel = localChannel;

        return Task.CompletedTask;
    }

    private Task ChangeSelectedButtonIcon(int icon)
    {
        if(_selectedButton is not null)
            _selectedButton.Icon = icon;

        return Task.CompletedTask;
    }

    private Task ChangeSelectedButtonColor(int color)
    {
        if(_selectedButton is not null)
            _selectedButton.Color = color;

        return Task.CompletedTask;
    }

    private void SelectButton(LiveControlButtonCfg button)
    {
        _selectedButton = button;
    }

    private void AddButton()
    {
        if(_control is null)
            return;

        _control.Buttons ??= new List<LiveControlButtonCfg>();

        if(_control.Buttons.Count >= MaxButtons)
        {
            _error = $"Достигнут предел: {MaxButtons} кнопок.";
            return;
        }

        int pageCount = _control.Buttons.Count(button => button.Page == _canvasPage);
        if(_gridLayoutEnabled && pageCount >= ButtonGridCapacity)
        {
            _error = "В сетке 6 × 4 на одной странице можно разместить не более 24 кнопок.";
            return;
        }

        int local = Enumerable.Range(1, MaxButtons)
            .FirstOrDefault(candidate => _control.Buttons.All(button => button.Local != candidate));

        if(local == 0)
            return;

        int x;
        int y;

        if(_gridLayoutEnabled)
        {
            var occupied = _control.Buttons
                .Where(button => button.Page == _canvasPage)
                .Select(button => GetGridCellIndexFromCoordinates(button.PosX, button.PosY))
                .Where(index => index >= 0)
                .ToHashSet();

            int freeCell = Enumerable.Range(0, ButtonGridCapacity)
                .FirstOrDefault(index => !occupied.Contains(index), -1);
            if(freeCell < 0)
                return;

            (x, y) = GetButtonGridPosition(freeCell);
        }
        else
        {
            int column = pageCount % 5;
            int row = pageCount / 5 % 4;
            x = Math.Min(12 + column * 135, (int)(ButtonCanvasWidth - ButtonVisualWidth));
            y = Math.Min(12 + row * 120, (int)(ButtonCanvasHeight - ButtonVisualHeight));
        }

        var button = new LiveControlButtonCfg
        {
            Local = local,
            Page = _canvasPage,
            LocalChannel = _control.Channels?
                .FirstOrDefault(channel => channel.Index != 0)?.Local ?? 0,
            PosX = x,
            PosY = y,
            Icon = 0,
            Color = 0
        };

        _control.Buttons.Add(button);
        _control.PageCount = Math.Max(_control.PageCount, _canvasPage);
        if(_gridLayoutEnabled)
            _freeButtonPositions[button.Local] = (x, y);

        _selectedButton = button;
        _error = null;
    }

    private void RemoveSelectedButton()
    {
        if(_control?.Buttons is null || _selectedButton is null)
            return;

        _control.Buttons.Remove(_selectedButton);
        _freeButtonPositions.Remove(_selectedButton.Local);
        _selectedButton = null;
    }

    private async Task BeginButtonDrag(LiveControlButtonCfg button, PointerEventArgs args)
    {
        _selectedButton = button;

        if(!_canEditConfig)
            return;

        _draggingButton = button;
        _dragStartX = button.PosX;
        _dragStartY = button.PosY;

        var point = await JS.InvokeAsync<CanvasPoint>(
            "adlButtonEditor.getCanvasPoint",
            _buttonCanvasElement,
            args.ClientX,
            args.ClientY,
            ButtonCanvasWidth,
            ButtonCanvasHeight);

        _dragOffsetX = point.X - button.PosX;
        _dragOffsetY = point.Y - button.PosY;

        _canvasScaleX = point.ScaleX > 0 ? point.ScaleX : 1;
        _canvasScaleY = point.ScaleY > 0 ? point.ScaleY : 1;

        try
        {
            _pointerCaptureActive = await JS.InvokeAsync<bool>(
                "adlButtonEditor.capturePointer",
                _buttonCanvasElement,
                args.PointerId);
        }
        catch(JSException)
        {
            _pointerCaptureActive = false;
            // При недоступном захвате используем резервное вычисление координат через JS.
        }
    }

    private async Task HandleButtonPointerMove(PointerEventArgs args)
    {
        if(_draggingButton is null)
            return;

        CanvasPoint point;
        if(_pointerCaptureActive)
        {
            // После setPointerCapture target события — весь холст, поэтому координаты OffsetX/Y
            // можно пересчитать в логические 800×490 без дополнительного JS round-trip.
            point = new CanvasPoint
            {
                X = args.OffsetX * _canvasScaleX,
                Y = args.OffsetY * _canvasScaleY
            };
        }
        else
        {
            point = await JS.InvokeAsync<CanvasPoint>(
                "adlButtonEditor.getCanvasPoint",
                _buttonCanvasElement,
                args.ClientX,
                args.ClientY,
                ButtonCanvasWidth,
                ButtonCanvasHeight);
        }

        _draggingButton.PosX = Math.Clamp(
            (int)Math.Round(point.X - _dragOffsetX),
            0,
            (int)(ButtonCanvasWidth - ButtonVisualWidth));

        _draggingButton.PosY = Math.Clamp(
            (int)Math.Round(point.Y - _dragOffsetY),
            0,
            (int)(ButtonCanvasHeight - ButtonVisualHeight));
    }

    private Task HandleButtonPointerUp(PointerEventArgs args)
    {
        if(_draggingButton is null)
            return Task.CompletedTask;

        var button = _draggingButton;

        if(_gridLayoutEnabled)
        {
            int sourceCell = GetGridCellIndexFromCoordinates(_dragStartX, _dragStartY);
            int targetCell = GetGridCellIndexAtButtonPosition(button.PosX, button.PosY);
            var targetPosition = GetButtonGridPosition(targetCell);

            var targetButton = _control?.Buttons?
                .Where(candidate => candidate.Page == button.Page)
                .OrderBy(candidate => candidate.Local)
                .Take(ButtonGridCapacity)
                .FirstOrDefault(candidate =>
                    candidate != button &&
                    GetGridCellIndexFromCoordinates(candidate.PosX, candidate.PosY) == targetCell);

            if(targetButton is not null && sourceCell >= 0)
            {
                var sourcePosition = GetButtonGridPosition(sourceCell);
                targetButton.PosX = sourcePosition.X;
                targetButton.PosY = sourcePosition.Y;
            }

            button.PosX = targetPosition.X;
            button.PosY = targetPosition.Y;
        }

        _draggingButton = null;
        _pointerCaptureActive = false;
        return Task.CompletedTask;
    }

    private Task HandleButtonPointerCancel(PointerEventArgs args)
    {
        if(_draggingButton is not null)
        {
            _draggingButton.PosX = _dragStartX;
            _draggingButton.PosY = _dragStartY;
        }

        _draggingButton = null;
        _pointerCaptureActive = false;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Импортирует конфигурацию из выбранного файла.
    /// Поддерживает все типы DeviceConfigDtoBase.
    /// </summary>
    private async Task ImportConfigurationAsync(
        InputFileChangeEventArgs args)
    {
        if(_importing)
            return;

        _importing = true;
        _importError = null;
        _importInfo = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(
                    AdlPermissions.ConfigImport))
            {
                throw new InvalidOperationException(
                    "Недостаточно прав для импорта конфигурации.");
            }

            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigEdit))
            {
                throw new InvalidOperationException("Недостаточно прав для заполнения конфигурации.");
            }

            var file = args.File;
            var actualExtension = Path.GetExtension(file.Name);

            var expectedExtension = GetDeviceImportExtension();

            var isJson = actualExtension.Equals(".json", StringComparison.OrdinalIgnoreCase);

            var isDeviceFile = expectedExtension is not null &&
                actualExtension.Equals(
                    expectedExtension,
                    StringComparison.OrdinalIgnoreCase);

            if(!isJson && !isDeviceFile)
            {
                _importError = expectedExtension is null
                    ? $"Для устройства «{Device.Type}» разрешён только формат JSON."
                    : $"Для устройства «{Device.Type}» разрешены только форматы JSON и {expectedExtension}.";

                return;
            }

            string json;

            using(var stream = file.OpenReadStream(MaxImportSize))
            using(var reader = new StreamReader(
                       stream,
                       Encoding.UTF8,
                       detectEncodingFromByteOrderMarks: true))
            {
                json = await reader.ReadToEndAsync();
            }

            // Полиморфная десериализация через configType.
            var config = DeviceConfigFileService.Deserialize(json);

            // Проверяем совместимость с выбранным устройством.
            if(!DeviceConfigFileService.IsCompatible(
                    Device.Type,
                    config))
            {
                throw new InvalidOperationException(
                    $"Тип конфигурации в файле не соответствует " +
                    $"устройству {Device.Type}. " +
                    $"Файл содержит {config.GetType().Name}.");
            }

            // JSON оставляем для совместимости со старыми файлами WinForms.
            if(actualExtension != ".json" &&
                actualExtension != expectedExtension)
            {
                throw new InvalidOperationException($"Для этой конфигурации ожидается файл " + $"{expectedExtension}, получен {actualExtension}.");
            }

            ApplyImportedConfiguration(config);

            _error = null;
            _importError = null;
            _parametersError = null;

            _importInfo = $"Конфигурация успешно загружена из файла {file.Name}.";
        }
        catch(Exception ex)
        {
            _importError = ex.GetBaseException().Message;
        }
        finally
        {
            _importing = false;
        }
    }

    /// <summary>
    /// Возвращает расширение файла конфигурации для текущего типа устройства.
    /// </summary>
    private string? GetDeviceImportExtension()
    {
        var type = new string((Device.Type ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        return type switch
        {
            "PU6" => ".pu6",

            "PUBW" or "PU24" or "PU24BW" or "PUBLACKANDWHITE" => ".pubw",

            "PU" or "PUCOLOR" or "PU24C" => ".pu",

            "IKB" or "IKB24" => ".ikb",

            "EXEC" => ".exec",

            "DIM220" or "DIMMER220" => ".dim220",

            "DIMCABINET" or "DIMMERCABINET" => ".dimcabinet",

            "NETGATE" => ".netgate",

            _ => null
        };
    }

    /// <summary>
    /// Возвращает список допустимых расширений для HTML-фильтра выбора файла.
    /// </summary>
    private string GetImportAcceptAttribute()
    {
        var extension = GetDeviceImportExtension();

        return extension is null ? ".json" : $".json,{extension}";
    }

    /// <summary>
    /// Открывает системный диалог выбора файла конфигурации.
    /// </summary>
    private async Task OpenImportPicker()
    {
        if(!_canImportConfig || _loading || _saving || _importing)
            return;

        try
        {
            await JS.InvokeVoidAsync("adlDownload.openFilePicker", "device-config-file-input");
        }
        catch(Exception ex)
        {
            _importError = $"Не удалось открыть выбор файла: {ex.Message}";
        }
    }

    /// <summary>
    /// Переносит импортированные данные DTO в модели полей диалога.
    /// </summary>
    private void ApplyImportedConfiguration(
        DeviceConfigDtoBase config)
    {
        _exec = null;
        _control = null;
        _netGate = null;

        switch(config)
        {
            case Dimmer220ConfigDto dimmer:
                {
                    _exec = new LiveExecConfig
                    {
                        Block = dimmer.Block > 0 ? dimmer.Block : Math.Max(1, Device.Block),
                        StartChannel = int.TryParse(dimmer.BaseChannel, out var startChannel)
                            ? startChannel
                            : 0,
                        CoreVersion = dimmer.CoreVersion,
                        DeviceName = dimmer.DeviceName,
                        ConfigurationState = dimmer.ConfigurationState,
                        FirmwareRequestFlag = dimmer.FirmwareRequestFlag,
                        DeviceBlock = dimmer.DeviceBlock,
                        TargetTemperature = dimmer.TargetTemperature,
                        ArtnetNet2Enabled = dimmer.ArtnetNet2Enabled,
                        ArtnetNet10Enabled = dimmer.ArtnetNet10Enabled,
                        ArtnetNet2Address = dimmer.ArtnetNet2Address,
                        ArtnetNet2Netmask = dimmer.ArtnetNet2Netmask,
                        ArtnetNet10Address = dimmer.ArtnetNet10Address,
                        ArtnetNet10Netmask = dimmer.ArtnetNet10Netmask,
                        StatusTransport = dimmer.StatusTransport,
                        StatusMulticastAddress = dimmer.StatusMulticastAddress,
                        IgmpAddresses = dimmer.IgmpAddresses?.ToList() ?? new(),
                        Channels = dimmer.Channels?.ToList() ?? new(),
                        Streams = dimmer.Streams?.ToList() ?? new()
                    };

                    UpdateExecBlock();
                    break;
                }

            case ExecConfigDto exec:
                {
                    _exec = new LiveExecConfig
                    {
                        Block = exec.Block > 0 ? exec.Block : Math.Max(1, Device.Block),

                        Channels = exec.Channels?.ToList() ?? new(),
                        Streams = exec.Streams?.ToList() ?? new()
                    };

                    UpdateExecBlock();
                    break;
                }

            case PuConfigDtoBase pu:
                {
                    _control = new LiveControlConfig
                    {
                        Block = pu.Block > 0 ? pu.Block : Math.Max(1, Device.Block),

                        Priority = pu.Priority,
                        PictureSwitchTime = pu.PictureSwitchTime,
                        PageCount = pu.PageCount,
                        SwapX = pu.SwapX,
                        SwapY = pu.SwapY,
                        Brightness = pu.Brightness,
                        BrightnessSleep = pu.BrightnessSleep,
                        SleepTimeout = pu.SleepTimeout,

                        Channels = pu.Channels?.ToList() ?? new(),
                        Groups = pu.Groups?.ToList() ?? new(),
                        Pictures = pu.Pictures?.ToList() ?? new(),
                        Buttons = pu.Buttons?.ToList() ?? new()
                    };

                    UpdateControlBlock();
                    InitializeButtonEditorState();
                    break;
                }

            case NetGateConfigDto gate:
                {
                    _netGate = NormalizeNetGate(gate);
                    _importInfo = "Конфигурация NETGATE загружена. " + "Запись этой конфигурации на устройство пока не реализована.";
                    break;
                }

            default:
                throw new NotSupportedException(
                    $"Тип {config.GetType().Name} не поддерживается.");
        }

        var physicalSid = _deviceParameters.Sid;
        var physicalUuid = _deviceParameters.Uuid;

        _deviceParameters = new DeviceParameters
        {
            Sid = !string.IsNullOrWhiteSpace(physicalSid) ? physicalSid : Device.SystemId.ToString("X8"),

            Uuid = config.Uuid?.ToString("D") ?? physicalUuid ?? (Device.Uuid != Guid.Empty ? Device.Uuid.ToString("D") : string.Empty),

            Mac = config.Mac ?? string.Empty,
            Ip = config.Ip ?? string.Empty,
            Mask = config.Mask ?? string.Empty,
            Gateway = config.Gateway ?? string.Empty
        };

        SetImportedIdentityReferences(config.PkListSid, config.PkListUuid);
    }

    /// <summary>
    /// Нормализует вложенные коллекции NETGATE после десериализации.
    /// </summary>
    private static NetGateConfigDto NormalizeNetGate(
        NetGateConfigDto config)
    {
        config.Conveyors ??= new();
        config.Channels ??= new();
        config.Pictures ??= new();

        foreach(var conveyor in config.Conveyors)
        {
            conveyor.SourceA ??= new();
            conveyor.SourceB ??= new();
            conveyor.SourceC ??= new();
            conveyor.Destination ??= new();

            conveyor.SourceA.Protocol ??= string.Empty;
            conveyor.SourceB.Protocol ??= string.Empty;
            conveyor.SourceC.Protocol ??= string.Empty;
            conveyor.Destination.Protocol ??= string.Empty;
        }

        return config;
    }

    /// <summary>
    /// Записывает конфигурацию на устройство и сохраняет полный DTO в БД.
    /// Для NETGATE (сетевая запись пока не реализована) выполняет сохранение DTO только в БД.
    /// </summary>
    private async Task Save()
    {
        if(_saving)
            return;

        _saving = true;
        _error = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigEdit))
            {
                _error = "Недостаточно прав для изменения конфигурации.";
                return;
            }

            var dto = BuildCurrentDatabaseDto();

            await ValidateDatabaseIdentityAsync(dto);

            await PrepareExistingDatabaseRecordAsync(dto);

            if(_netGate is not null)
            {
                var netGateId = await ConfigRepository.SaveAsync(dto);
                _importInfo = $"Конфигурация NETGATE сохранена в БД. ID записи: {netGateId}.";
                MudDialog.Close(DialogResult.Ok(true));
                return;
            }

            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigWriteDevice))
            {
                _error = "Недостаточно прав для записи на устройство.";
                return;
            }

            if(_exec is null && _control is null)
            {
                _error = "Нет конфигурации для записи.";
                return;
            }

            var parameters = BuildDeviceParametersForWrite(dto);

            var parameterResult = Runtime.WriteDeviceParameters(
                Device.Address,
                Device.Port,
                parameters);

            if(!parameterResult.Success)
            {
                _error = "Не удалось отправить SID/UUID и сетевые параметры: " +
                         parameterResult.Error;
                return;
            }

            _deviceParameters = parameters;

            (bool Success, string? Error) writeResult;

            if(_exec is not null)
            {
                writeResult = await Runtime.WriteExecConfigAsync(
                    Device.Address,
                    Device.Port,
                    _exec);
            }
            else
            {
                writeResult = await Runtime.WriteControlConfigAsync(
                    Device.Address,
                    Device.Port,
                    _control!);
            }

            if(!writeResult.Success)
            {
                _error = "Параметры SID/UUID отправлены, но устройство не подтвердило " +
                         "запись основной конфигурации: " + writeResult.Error;
                return;
            }

            try
            {
                await ConfigRepository.SaveAsync(dto);
            }
            catch(Exception dbException)
            {
                _error = "Устройство подтвердило запись конфигурации, но сохранить " +
                         "её в БД не удалось: " + dbException.GetBaseException().Message;
                return;
            }

            MudDialog.Close(DialogResult.Ok(true));
        }
        catch(Exception ex)
        {
            _error = ex.GetBaseException().Message;
        }
        finally
        {
            _saving = false;
        }
    }


    /// <summary>
    /// Отправляет отдельный флаг запроса прошивки DIM220.
    /// Он не используется при обычном сохранении конфигурации.
    /// </summary>
    private async Task RequestDim220FirmwareAsync()
    {
        if(_firmwareRequesting || !_canWriteConfig ||
           !LiveDeviceTypes.IsDim220(Device.Type))
            return;

        _firmwareRequesting = true;
        _dimmerActionInfo = null;

        try
        {
            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigWriteDevice))
            {
                _dimmerActionInfo = "Недостаточно прав для отправки команды устройству.";
                return;
            }

            var result = await Runtime.RequestDim220FirmwareAsync(
                Device.Address,
                Device.Port);

            _dimmerActionInfo = result.Success
                ? "Флаг DeviceFirmware=0 принят устройством."
                : result.Error ?? "Не удалось отправить запрос прошивки.";
        }
        catch(Exception ex)
        {
            _dimmerActionInfo = ex.GetBaseException().Message;
        }
        finally
        {
            _firmwareRequesting = false;
        }
    }

    /// <summary>
    /// Пересчёт глобальных каналов EXEC.
    /// </summary>
    private void UpdateExecBlock()
    {
        if(_exec == null)
            return;

        var baseChannel = _exec.GetBaseChannel();

        foreach(var channel in _exec.Channels)
        {
            channel.GlobalIndex =
                baseChannel + channel.Local - 1;
        }
    }

    /// <summary>
    /// Обновляет глобальные индексы каналов DIM220 после изменения DeviceStartChannel.
    /// </summary>
    private void UpdateExecStartChannel()
    {
        if(_exec is null)
            return;

        if(_exec.StartChannel < 1)
            _exec.StartChannel = 1;

        foreach(var channel in _exec.Channels)
            channel.GlobalIndex = _exec.StartChannel + channel.Local - 1;
    }

    /// <summary>
    /// Пересчёт индексов каналов ПУ.
    /// </summary>
    private void UpdateControlBlock()
    {
        if(_control == null)
            return;

        var baseChannel =
            1 + (_control.Block - 1) *
            LiveConfigDefaults.ChannelsPerBlock;

        foreach(var channel in _control.Channels)
        {
            channel.Index =
                baseChannel + channel.Local - 1;
        }
    }

    /// <summary>
    /// Закрытие диалога.
    /// </summary>
    private void Close()
    {
        MudDialog.Cancel();
    }
}
