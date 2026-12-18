using System.Collections.ObjectModel;
using AdlpdsConfig.Infrastructure;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Backup;
using AdlpLib.Core;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>Строка таблицы секций бэкапа; флажок «Сохранять» уведомляет окно об изменении.</summary>
public sealed partial class BackupSectionRow : ObservableObject
{
    [ObservableProperty] private bool _selected = true;

    public int Index { get; init; }
    public string Type { get; init; } = "";
    public string Name { get; init; } = "";
    public int BlockCount { get; init; }
    public int BlockSize { get; init; }
    public int Nominal { get; init; }
}

/// <summary>Элемент списка сохранённых бэкапов устройства.</summary>
public sealed class BackupListItem
{
    public BackupListItem(BackupFile file, DateTime time)
    {
        File = file;
        Display = $"{file.DeviceType} block{file.DeviceBlock} | {time:dd.MM.yyyy HH:mm} | {file.Uuid} | секций: {file.Sections.Count}";
    }

    public BackupFile File { get; }
    public string Display { get; }
}

/// <summary>Окно бэкапа настроек устройства: скан секций, сохранение в файл, загрузка на устройство.</summary>
internal sealed partial class BackupViewModel : ViewModelBase
{
    private enum Op : byte { None, Scan, Save }

    private readonly AdlpdsService _svc;
    private readonly Device _device;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private Op _op = Op.None;
    private bool _scanDone;
    private string _saveFileName = "";
    private int[] _saveIndices = Array.Empty<int>();

    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private BackupListItem? _selectedBackupItem;

    /// <summary>Выбранный бэкап: из списка или открытый из файла.</summary>
    [ObservableProperty] private BackupFile? _selectedBackupFile;

    public BackupViewModel(IDialogService dialogs, AdlpdsService svc, Device device) : base(dialogs)
    {
        _svc = svc;
        _device = device;
        _poll.Tick += (_, _) => PollTick();
    }

    public override string Title => $"Бэкап: {_device.Name} block {_device.Block}";

    public string DeviceInfo =>
        $"{_device.Name} block {_device.Block}   IP={_device.Endpoint?.Address}   UUID={_device.Uuid}";

    public ObservableCollection<BackupSectionRow> Sections { get; } = new();

    public ObservableCollection<BackupListItem> Backups { get; } = new();

    // ----- Доступность кнопок -----

    private bool IsBusy => _op != Op.None;
    private bool HasChecked => Sections.Any(r => r.Selected);

    public bool CanScan => !IsBusy;
    public bool CanSelectAll => !IsBusy && Sections.Count > 0;
    public bool CanSave => !IsBusy && _scanDone && Sections.Count > 0 && HasChecked;
    public bool CanLoad => !IsBusy && SelectedBackupFile != null && Sections.Count > 0 && HasChecked;
    public bool CanRefresh => !IsBusy;
    public bool CanFromFile => !IsBusy;

    private void UpdateButtons()
    {
        OnPropertyChanged(nameof(CanScan));
        OnPropertyChanged(nameof(CanSelectAll));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanLoad));
        OnPropertyChanged(nameof(CanRefresh));
        OnPropertyChanged(nameof(CanFromFile));
    }

    partial void OnSelectedBackupItemChanged(BackupListItem? value) => SelectedBackupFile = value?.File;

    partial void OnSelectedBackupFileChanged(BackupFile? value) => UpdateButtons();

    // ----- Жизненный цикл -----

    public override Task OnOpenedAsync()
    {
        Directory.CreateDirectory(AdlpdsService.BackupsDir);
        RefreshBackups();
        _poll.Start();
        UpdateButtons();
        return Task.CompletedTask;
    }

    public override void OnClosed()
    {
        base.OnClosed();
        _poll.Stop();
    }

    // ----- Скан и опрос устройства -----

    /// <summary>Начать (или дождаться) старта скана секций.</summary>
    private void StartScan()
    {
        if(_scanDone || _op != Op.None)
            return;

        if(_svc.RequestBackup(_device, false))
        {
            _op = Op.Scan;
            StatusText = "Скан секций...";
            UpdateButtons();
        }
        // Иначе устройство занято другим процессом — повторяем в следующем тике.
    }

    private void PollTick()
    {
        if(_op == Op.None)
        {
            if(!_scanDone)
                StartScan();
            UpdateButtons();
            return;
        }

        var bd = _svc.GetBackedupDevice(_device);
        if(bd == null || !bd.IsCompleted())
            return;

        switch(_op)
        {
            case Op.Scan:
                if(bd.BackupSupported)
                {
                    if(bd.IsCompletedOk())
                    {
                        FillSections(bd.GetSections());
                        StatusText = $"Скан завершён. Секций: {Sections.Count}.";
                    }
                    else
                        StatusText = "Ошибка скана: " + (bd.ErrorMessage ?? "неизвестно");
                }
                else
                    StatusText = "Устройство не поддерживает бэкап настроек.";

                _scanDone = true;
                _op = Op.None;
                break;

            case Op.Save:
                if(bd.IsCompletedOk())
                {
                    if(_svc.SaveBackup(_device, _saveFileName, _saveIndices))
                    {
                        StatusText = $"Бэкап сохранён: {Path.GetFileName(_saveFileName)}";
                        RefreshBackups();
                    }
                    else
                        StatusText = "Ошибка сохранения файла бэкапа.";
                }
                else
                    StatusText = "Ошибка выгрузки данных: " + (bd.ErrorMessage ?? "неизвестно");

                _op = Op.None;
                break;
        }

        UpdateButtons();
    }

    private void FillSections(BackupSectionData[] sections)
    {
        Sections.Clear();
        foreach(var s in sections)
        {
            var row = new BackupSectionRow
            {
                Selected = true,
                Index = s.Index,
                Type = s.Type.ToString(),
                Name = s.Name,
                BlockCount = s.BlockCount,
                BlockSize = s.BlockSize,
                Nominal = s.BlockCount * s.BlockSize
            };
            row.PropertyChanged += (_, _) => UpdateButtons();
            Sections.Add(row);
        }
    }

    private int[] GetCheckedIndices() => Sections.Where(r => r.Selected).Select(r => r.Index).ToArray();

    // ----- Команды -----

    [RelayCommand]
    private void Scan()
    {
        _scanDone = false;
        Sections.Clear();
        SelectedBackupItem = null;
        SelectedBackupFile = null;
        StartScan();
        UpdateButtons();
    }

    [RelayCommand]
    private void SelectAll()
    {
        bool all = Sections.Count > 0 && Sections.All(r => r.Selected);
        foreach(var row in Sections)
            row.Selected = !all;

        UpdateButtons();
    }

    [RelayCommand]
    private Task SaveBackup() => Safe(async () =>
    {
        var indices = GetCheckedIndices();
        if(indices.Length == 0)
        {
            await Info("Отметьте галочками секции для сохранения.", Title);
            return;
        }

        if(!_scanDone)
        {
            await Info("Сначала выполните скан секций.", Title);
            return;
        }

        var file = await Dialogs.SaveFileAsync("Сохранить бэкап",
            $"{_device.Name}_{_device.Block}_{DateTime.Now:yyyyMMdd-HHmmss}.bak", "bak",
            FileDialogs.Type("Бэкап", "*.bak"), FileDialogs.All);
        if(file == null)
            return;

        string? path = FileDialogs.LocalPath(file);
        if(path == null)
        {
            await Info("Выбранный файл недоступен как локальный путь.", Title);
            return;
        }

        if(!_svc.RequestBackup(_device, true))
        {
            StatusText = "Устройство занято другим процессом, повторите позже.";
            return;
        }

        _saveFileName = path;
        _saveIndices = indices;
        _op = Op.Save;
        StatusText = "Загрузка данных с устройства...";
        UpdateButtons();
    });

    [RelayCommand]
    private Task LoadBackup() => Safe(async () =>
    {
        var file = SelectedBackupFile;
        if(file == null)
            return;

        var indices = GetCheckedIndices();
        if(indices.Length == 0)
        {
            await Info("Отметьте галочками секции для загрузки.", Title);
            return;
        }

        if(!file.Matches(_device.Name, _device.Block))
        {
            await Info($"Бэкап не подходит к устройству:\nфайл: {file.DeviceType} block {file.DeviceBlock}\nустройство: {_device.Name} block {_device.Block}", Title);
            return;
        }

        if(file.Uuid != Guid.Empty && _device.Uuid != Guid.Empty && file.Uuid != _device.Uuid)
        {
            bool yes = await Dialogs.ConfirmAsync(
                "UUID бэкапа отличается от UUID устройства (замена по поломке). Продолжить?", Title);
            if(!yes)
                return;
        }

        if(_svc.UploadBackup(_device, file, indices))
            StatusText = $"Бэкап отправлен на устройство (секций: {indices.Length}).";
        else
            await Info("Не удалось отправить бэкап на устройство.", Title);
    });

    [RelayCommand]
    private Task FromFile() => Safe(async () =>
    {
        var picked = await Dialogs.OpenFileAsync("Открыть файл бэкапа",
            FileDialogs.Type("Бэкап", "*.bak"), FileDialogs.All);
        if(picked == null)
            return;

        string? path = FileDialogs.LocalPath(picked);
        if(path == null)
        {
            await Info("Выбранный файл недоступен как локальный путь.", Title);
            return;
        }

        var file = _svc.LoadBackupFile(path);
        if(file == null)
        {
            await Info("Не удалось прочитать файл бэкапа.", Title);
            return;
        }

        SelectedBackupFile = file;
        StatusText = $"Выбран файл: {path}";
    });

    [RelayCommand]
    private void Refresh() => RefreshBackups();

    [RelayCommand]
    private void CloseWindow() => Close();

    private void RefreshBackups()
    {
        Backups.Clear();
        SelectedBackupItem = null;
        SelectedBackupFile = null;

        var dir = AdlpdsService.BackupsDir;
        if(Directory.Exists(dir))
        {
            foreach(var f in Directory.GetFiles(dir, "*.bak"))
            {
                var file = _svc.LoadBackupFile(f);
                if(file == null || !file.Matches(_device.Name, _device.Block))
                    continue;

                var time = file.Timestamp != DateTime.MinValue
                    ? file.Timestamp
                    : System.IO.File.GetLastWriteTime(f);
                Backups.Add(new BackupListItem(file, time));
            }
        }

        UpdateButtons();
    }
}
