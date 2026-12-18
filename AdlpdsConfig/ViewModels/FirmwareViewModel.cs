using System.Collections.ObjectModel;
using AdlpdsConfig.Infrastructure;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Core;
using AdlpLib.Core.Modules.Types;
using AdlpLib.Fw;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>Элемент списка прошивок каталога firmware (.adlfw или спека .yaml/.yml).</summary>
public sealed class FirmwareListItem
{
    public FirmwareListItem(string fileName, AdlFirmwareFile? file, string type = "")
    {
        FileName = fileName;
        File = file;

        string name = Path.GetFileName(fileName);
        Display = file != null
            ? $"{file.DeviceType} {file.SoftwareVersion} | {name}"
            : type.Length > 0 ? $"{type} | {name}" : name;
    }

    public string FileName { get; }
    public AdlFirmwareFile? File { get; }
    public string Display { get; }
}

/// <summary>Окно прошивки устройства: выбор файла, определение типа через DETECT, прогресс записи.</summary>
internal sealed partial class FirmwareViewModel : ViewModelBase
{
    private readonly AdlpdsService _svc;
    private readonly Device _device;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private AdlFirmwareFile? _firmware;
    private FirmwaredDevice? _fwDev;
    private bool _done;

    private FirmwaredDevice? _probeDev;
    private DateTime _probeStart;
    private bool _probeDone;

    /// <summary>Тип устройства (из DETECT idx 0; пока не определён — из сканирования).</summary>
    private string _deviceType;

    [ObservableProperty] private string _typeText;
    [ObservableProperty] private string _firmwareInfoText = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private FirmwareListItem? _selectedFile;

    public FirmwareViewModel(IDialogService dialogs, AdlpdsService svc, Device device) : base(dialogs)
    {
        _svc = svc;
        _device = device;
        _deviceType = device.Name ?? "";
        _typeText = $"Тип: {_deviceType}";

        _poll.Tick += (_, _) => PollTick();
    }

    public override string Title => $"Прошивка: {_device.Name} block {_device.Block}";

    public string DeviceInfo =>
        $"{_device.Name} block {_device.Block}   IP={_device.Endpoint?.Address}   UUID={_device.Uuid}";

    public ObservableCollection<FirmwareListItem> Files { get; } = new();

    // ----- Доступность кнопок -----

    private bool IsBusy => _fwDev != null && !_done;

    public bool CanFlash => _firmware != null && !IsBusy;
    public bool CanOpen => !IsBusy;
    public bool CanRefresh => !IsBusy;

    private void UpdateButtons()
    {
        OnPropertyChanged(nameof(CanFlash));
        OnPropertyChanged(nameof(CanOpen));
        OnPropertyChanged(nameof(CanRefresh));
    }

    // ----- Жизненный цикл -----

    public override Task OnOpenedAsync()
    {
        Directory.CreateDirectory(AdlpdsService.FirmwareDir);
        RefreshFiles();
        _poll.Start();

        // Определим тип устройства через DETECT (idx 0 — тип, 1 — версия ПО, 2 — производитель)
        _probeDev = _svc.ProbeFirmwareDevice(_device);
        _probeStart = DateTime.Now;

        UpdateButtons();
        return Task.CompletedTask;
    }

    public override void OnClosed()
    {
        base.OnClosed();
        _poll.Stop();
    }

    // ----- Определение типа и список файлов -----

    private bool TypeMatches(string? type)
    {
        if(string.IsNullOrWhiteSpace(_deviceType))
            return true;
        if(string.IsNullOrWhiteSpace(type))
            return false;
        return string.Equals(type.Trim(), _deviceType.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateProbe()
    {
        if(_probeDev == null || _probeDone)
            return;

        var type = _probeDev.DeviceName;
        if(type != null && (DateTime.Now - _probeStart).TotalMilliseconds > 300)
        {
            _probeDone = true;
            _deviceType = type;
            TypeText = $"Тип: {_deviceType}";
            StatusText = $"Тип устройства: {_deviceType}, ПО: {_probeDev.DeviceVersion}, производитель: {_probeDev.DeviceManufacturer}";
            RefreshFiles();
        }
        else if((DateTime.Now - _probeStart).TotalSeconds > 35)
        {
            // Устройство не ответило на DETECT — остаёмся на типе из сканирования
            _probeDone = true;
            StatusText = "Не удалось определить тип с устройства; используется тип из сканирования.";
        }
    }

    private void RefreshFiles()
    {
        Files.Clear();
        SelectedFile = null;

        var dir = AdlpdsService.FirmwareDir;
        if(Directory.Exists(dir))
        {
            foreach(var f in Directory.GetFiles(dir, "*.adlfw"))
            {
                var file = _svc.LoadFirmwareFile(f);
                if(file != null && TypeMatches(file.DeviceType))
                    Files.Add(new FirmwareListItem(f, file));
            }

            foreach(var pattern in new[] { "*.yaml", "*.yml" })
            {
                foreach(var f in Directory.GetFiles(dir, pattern))
                {
                    string type;
                    try { type = AdlFirmwareSpec.Load(f, out _).DeviceType; }
                    catch { continue; }

                    if(TypeMatches(type))
                        Files.Add(new FirmwareListItem(f, null, type));
                }
            }
        }

        if(Files.Count == 0)
            StatusText = $"Нет прошивок для типа «{_deviceType}» в каталоге firmware.";

        UpdateButtons();
    }

    partial void OnSelectedFileChanged(FirmwareListItem? value)
    {
        if(value != null)
        {
            _firmware = value.File ?? _svc.LoadFirmwareAny(value.FileName);
            ShowFirmware(value.FileName);
        }

        UpdateButtons();
    }

    private void ShowFirmware(string fileName)
    {
        if(_firmware == null)
        {
            StatusText = "Файл не загружен.";
            FirmwareInfoText = "";
            return;
        }

        FirmwareInfoText =
            $"Тип: {_firmware.DeviceType}\r\n" +
            $"Ядро: {_firmware.KernelVersion}\r\n" +
            $"ПО: {_firmware.SoftwareVersion}\r\n" +
            $"Сборка: {_firmware.BuildDate:dd.MM.yyyy HH:mm}\r\n" +
            $"Размер: {_firmware.Data.Length:N0} байт\r\n" +
            $"Описание: {_firmware.Description}\r\n" +
            $"Комментарий: {_firmware.Comment}\r\n" +
            $"Файл: {Path.GetFileName(fileName)}";

        StatusText = "Выбран файл: " + Path.GetFileName(fileName);
    }

    // ----- Команды -----

    [RelayCommand]
    private Task Open() => Safe(async () =>
    {
        var file = await Dialogs.OpenFileAsync("Открыть файл прошивки",
            FileDialogs.Type("Прошивка", "*.adlfw"),
            FileDialogs.Type("Спека", "*.yaml", "*.yml"),
            FileDialogs.All);
        if(file == null)
            return;

        string? path = FileDialogs.LocalPath(file);
        if(path == null)
        {
            await Info("Выбранный файл недоступен как локальный путь.", Title);
            return;
        }

        var fw = _svc.LoadFirmwareAny(path);
        if(fw == null)
        {
            await Info("Не удалось прочитать файл прошивки.", Title);
            return;
        }

        if(!TypeMatches(fw.DeviceType))
        {
            await Info($"Тип прошивки «{fw.DeviceType}» не соответствует устройству «{_deviceType}».", Title);
            return;
        }

        _firmware = fw;
        ShowFirmware(path);
        UpdateButtons();
    });

    [RelayCommand]
    private void Refresh() => RefreshFiles();

    [RelayCommand]
    private Task Flash() => Safe(async () =>
    {
        if(_firmware == null)
            return;

        if(_fwDev != null && !_done)
        {
            StatusText = "Прошивка уже идёт.";
            return;
        }

        var fw = _svc.FirmwareDevice(_device, _firmware);
        if(fw == null)
        {
            await Info("Не удалось начать прошивку: устройство уже прошивается или недоступно.", Title);
            return;
        }

        _fwDev = fw;
        _done = false;
        Progress = 0;
        StateText = "Запрос прошивки отправлен.";
        UpdateButtons();
    });

    [RelayCommand]
    private void CloseWindow() => Close();

    // ----- Опрос состояния прошивки -----

    private void PollTick()
    {
        UpdateProbe();

        if(_fwDev == null || _done)
        {
            UpdateButtons();
            return;
        }

        if(!_fwDev.IsCompleted())
        {
            Progress = _fwDev.ProgressPercent;
            StateText = $"{_fwDev.StateText}  [{_fwDev.CompleteBytes:N0} / {_fwDev.DataLength:N0}]";
            return;
        }

        _done = true;
        Progress = _fwDev.ProgressPercent;

        if(_fwDev.IsCompletedOk())
        {
            Progress = 100;
            StateText = "Прошивка успешно завершена.";
            StatusText = "Готово.";
        }
        else
        {
            StateText = "Прошивка завершилась с ошибкой.";
            StatusText = "Ошибка. См. консоль.";
        }

        UpdateButtons();
    }
}
