using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Threading;
using AdlpLib.Backup;
using AdlpLib.Core;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig;

internal sealed class fBackup : Window
{
    private readonly AdlpdsService mSvc;
    private readonly Device mDevice;

    private enum Op : byte { None, Scan, Save }

    private Op mOp = Op.None;
    private bool mScanDone = false;
    private string mSaveFileName = "";
    private int[] mSaveIndices = Array.Empty<int>();
    private BackupFile? mSelectedBackup = null;

    private readonly DispatcherTimer tPoll = new() { Interval = TimeSpan.FromMilliseconds(500) };

    /// <summary>Строка таблицы секций; флажок «Сохранять» уведомляет окно об изменении.</summary>
    private sealed class SectionRow : INotifyPropertyChanged
    {
        private bool _selected = true;
        public bool Selected
        {
            get => _selected;
            set
            {
                if(_selected == value) return;
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
            }
        }
        public int Index { get; init; }
        public string Type { get; init; } = "";
        public string Name { get; init; } = "";
        public int BlockCount { get; init; }
        public int BlockSize { get; init; }
        public int Nominal { get; init; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly ObservableCollection<SectionRow> _sections = new();

    private readonly TextBlock lInfo = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly DataGrid dgSections = new();
    private readonly ListBox lbBackups = new() { MinHeight = 100 };
    private readonly Button bScan = new() { Content = "Скан секций" };
    private readonly Button bSelectAll = new() { Content = "Все / снять" };
    private readonly Button bSave = new() { Content = "Сохранить бэкап…" };
    private readonly Button bLoad = new() { Content = "Загрузить на устройство" };
    private readonly Button bFromFile = new() { Content = "Из файла…" };
    private readonly Button bRefresh = new() { Content = "Обновить" };
    private readonly Button bClose = new() { Content = "Закрыть", MinWidth = 100 };
    private readonly TextBlock lStatus = new() { Foreground = Avalonia.Media.Brushes.DimGray, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public fBackup(AdlpdsService svc, Device device)
    {
        mSvc = svc;
        mDevice = device;

        Title = $"Бэкап: {device.Name} block {device.Block}";
        Width = 920;
        Height = 700;
        MinWidth = 760;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        lInfo.Text = $"{device.Name} block {device.Block}   IP={device.Endpoint?.Address}   UUID={device.Uuid}";

        BuildLayout();
        UpdateButtons();

        Opened += (_, _) => OnLoaded();
        Closed += (_, _) => tPoll.Stop();
    }

    private void BuildLayout()
    {
        dgSections.AutoGenerateColumns = false;
        dgSections.ItemsSource = _sections;
        dgSections.GridLinesVisibility = DataGridGridLinesVisibility.All;
        dgSections.CanUserSortColumns = false;
        dgSections.MinHeight = 200;
        dgSections.Columns.Add(new DataGridCheckBoxColumn { 
            Header = "Сохранять",
            Binding = new Binding(nameof(SectionRow.Selected))
                {
                    Mode = BindingMode.TwoWay
                }, 
            Width = new DataGridLength(90) });
        void Col(string h, string p, double w = 0) => dgSections.Columns.Add(new DataGridTextColumn
        {
            Header = h, Binding = new Binding(p), IsReadOnly = true,
            Width = w > 0 ? new DataGridLength(w) : new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        Col("№", nameof(SectionRow.Index), 60);
        Col("Тип", nameof(SectionRow.Type), 110);
        Col("Название", nameof(SectionRow.Name));
        Col("Блоков", nameof(SectionRow.BlockCount), 80);
        Col("Размер блока", nameof(SectionRow.BlockSize), 110);
        Col("Всего, байт", nameof(SectionRow.Nominal), 110);

        var secButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        secButtons.Children.Add(bScan);
        secButtons.Children.Add(bSelectAll);
        secButtons.Children.Add(bSave);

        var fileButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        fileButtons.Children.Add(bLoad);
        fileButtons.Children.Add(bFromFile);
        fileButtons.Children.Add(bRefresh);

        var root = new DockPanel { Margin = new Thickness(12) };
        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(bClose, Dock.Right);
        bClose.HorizontalContentAlignment = HorizontalAlignment.Center;
        bottom.Children.Add(bClose);
        bottom.Children.Add(lStatus);
        DockPanel.SetDock(bottom, Dock.Bottom);

        var top = new StackPanel { Spacing = 8 };
        top.Children.Add(lInfo);
        top.Children.Add(new TextBlock { Text = "Секции устройства", FontWeight = Avalonia.Media.FontWeight.SemiBold });
        DockPanel.SetDock(top, Dock.Top);

        var lower = new StackPanel { Spacing = 4 };
        lower.Children.Add(secButtons);
        lower.Children.Add(new TextBlock { Text = "Сохранённые бэкапы устройства", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
        lower.Children.Add(lbBackups);
        lower.Children.Add(fileButtons);
        DockPanel.SetDock(lower, Dock.Bottom);

        root.Children.Add(bottom);
        root.Children.Add(top);
        root.Children.Add(lower);
        root.Children.Add(dgSections);
        Content = root;

        bScan.Click += (_, _) => ScanClick();
        bSelectAll.Click += (_, _) => SelectAllClick();
        bSave.Click += async (_, _) => await SaveClickAsync();
        bLoad.Click += async (_, _) => await LoadClickAsync();
        bFromFile.Click += async (_, _) => await FromFileAsync();
        bRefresh.Click += (_, _) => RefreshBackups();
        bClose.Click += (_, _) => Close();
        lbBackups.SelectionChanged += (_, _) =>
        {
            mSelectedBackup = (lbBackups.SelectedItem as BackupListItem)?.File;
            UpdateButtons();
        };
        tPoll.Tick += (_, _) => PollTick();
    }

    private Task Info(string text) => Dialogs.Message(this, text, Title ?? "");

    private void OnLoaded()
    {
        Directory.CreateDirectory(AdlpdsService.BackupsDir);
        RefreshBackups();
        tPoll.Start();
    }

    /// <summary>Начать (или дождаться) старта скана секций</summary>
    private void StartScan()
    {
        if(mScanDone || mOp != Op.None)
            return;

        if(mSvc.RequestBackup(mDevice, false))
        {
            mOp = Op.Scan;
            SetStatus("Скан секций...");
            UpdateButtons();
        }
        // Иначе устройство занято другим процессом - повторяем в следующем тике.
    }

    private void PollTick()
    {
        if(mOp == Op.None)
        {
            if(!mScanDone)
                StartScan();
            UpdateButtons();
            return;
        }

        var bd = mSvc.GetBackedupDevice(mDevice);
        if(bd == null || !bd.IsCompleted())
            return;

        switch(mOp)
        {
            case Op.Scan:
                if(bd.BackupSupported)
                {
                    if(bd.IsCompletedOk())
                    {
                        FillSections(bd.GetSections());
                        SetStatus($"Скан завершён. Секций: {_sections.Count}.");
                    }
                    else
                        SetStatus("Ошибка скана: " + (bd.ErrorMessage ?? "неизвестно"));
                }
                else
                    SetStatus("Устройство не поддерживает бэкап настроек.");

                mScanDone = true;
                mOp = Op.None;
                break;

            case Op.Save:
                if(bd.IsCompletedOk())
                {
                    if(mSvc.SaveBackup(mDevice, mSaveFileName, mSaveIndices))
                    {
                        SetStatus($"Бэкап сохранён: {Path.GetFileName(mSaveFileName)}");
                        RefreshBackups();
                    }
                    else
                        SetStatus("Ошибка сохранения файла бэкапа.");
                }
                else
                    SetStatus("Ошибка выгрузки данных: " + (bd.ErrorMessage ?? "неизвестно"));

                mOp = Op.None;
                break;
        }

        UpdateButtons();
    }

    private void FillSections(BackupSectionData[] sections)
    {
        _sections.Clear();
        foreach(var s in sections)
        {
            var row = new SectionRow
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
            _sections.Add(row);
        }
    }

    private int[] GetCheckedIndices() => _sections.Where(r => r.Selected).Select(r => r.Index).ToArray();

    private void ScanClick()
    {
        mScanDone = false;
        _sections.Clear();
        mSelectedBackup = null;
        StartScan();
        UpdateButtons();
    }

    private void SelectAllClick()
    {
        bool all = _sections.Count > 0 && _sections.All(r => r.Selected);
        foreach(var row in _sections)
            row.Selected = !all;

        UpdateButtons();
    }

    private async Task SaveClickAsync()
    {
        var indices = GetCheckedIndices();
        if(indices.Length == 0)
        {
            await Info("Отметьте галочками секции для сохранения.");
            return;
        }

        if(!mScanDone)
        {
            await Info("Сначала выполните скан секций.");
            return;
        }

        var file = await FileDialogs.SaveFile(this, "Сохранить бэкап",
            $"{mDevice.Name}_{mDevice.Block}_{DateTime.Now:yyyyMMdd-HHmmss}.bak", "bak",
            FileDialogs.Type("Бэкап", "*.bak"), FileDialogs.All);
        if(file == null)
            return;

        string? path = FileDialogs.LocalPath(file);
        if(path == null)
        {
            await Info("Выбранный файл недоступен как локальный путь.");
            return;
        }

        if(!mSvc.RequestBackup(mDevice, true))
        {
            SetStatus("Устройство занято другим процессом, повторите позже.");
            return;
        }

        mSaveFileName = path;
        mSaveIndices = indices;
        mOp = Op.Save;
        SetStatus("Загрузка данных с устройства...");
        UpdateButtons();
    }

    private async Task LoadClickAsync()
    {
        var file = mSelectedBackup;
        if(file == null)
            return;

        var indices = GetCheckedIndices();
        if(indices.Length == 0)
        {
            await Info("Отметьте галочками секции для загрузки.");
            return;
        }

        if(!file.Matches(mDevice.Name, mDevice.Block))
        {
            await Info($"Бэкап не подходит к устройству:\nфайл: {file.DeviceType} block {file.DeviceBlock}\nустройство: {mDevice.Name} block {mDevice.Block}");
            return;
        }

        if(file.Uuid != Guid.Empty && mDevice.Uuid != Guid.Empty && file.Uuid != mDevice.Uuid)
        {
            bool yes = await Dialogs.Confirm(this,
                "UUID бэкапа отличается от UUID устройства (замена по поломке). Продолжить?",
                Title ?? "");
            if(!yes)
                return;
        }

        if(mSvc.UploadBackup(mDevice, file, indices))
            SetStatus($"Бэкап отправлен на устройство (секций: {indices.Length}).");
        else
            await Info("Не удалось отправить бэкап на устройство.");
    }

    private async Task FromFileAsync()
    {
        var picked = await FileDialogs.OpenFile(this, "Открыть файл бэкапа",
            FileDialogs.Type("Бэкап", "*.bak"), FileDialogs.All);
        if(picked == null)
            return;

        string? path = FileDialogs.LocalPath(picked);
        if(path == null)
        {
            await Info("Выбранный файл недоступен как локальный путь.");
            return;
        }

        var file = mSvc.LoadBackupFile(path);
        if(file == null)
        {
            await Info("Не удалось прочитать файл бэкапа.");
            return;
        }

        mSelectedBackup = file;
        SetStatus($"Выбран файл: {path}");
        UpdateButtons();
    }

    private void RefreshBackups()
    {
        var items = new List<BackupListItem>();
        mSelectedBackup = null;

        var dir = AdlpdsService.BackupsDir;
        if(Directory.Exists(dir))
        {
            foreach(var f in Directory.GetFiles(dir, "*.bak"))
            {
                var file = mSvc.LoadBackupFile(f);
                if(file == null || !file.Matches(mDevice.Name, mDevice.Block))
                    continue;

                var time = (file.Timestamp != DateTime.MinValue)
                    ? file.Timestamp
                    : System.IO.File.GetLastWriteTime(f);
                items.Add(new BackupListItem(file, time));
            }
        }

        lbBackups.ItemsSource = items;
        UpdateButtons();
    }

    private bool IsBusy => mOp != Op.None;

    private void UpdateButtons()
    {
        bool hasChecked = GetCheckedIndices().Length > 0;

        bScan.IsEnabled = !IsBusy;
        bSelectAll.IsEnabled = !IsBusy && _sections.Count > 0;
        bSave.IsEnabled = !IsBusy && mScanDone && _sections.Count > 0 && hasChecked;
        bLoad.IsEnabled = !IsBusy && mSelectedBackup != null && _sections.Count > 0 && hasChecked;
        bRefresh.IsEnabled = !IsBusy;
        bFromFile.IsEnabled = !IsBusy;
    }

    private void SetStatus(string text) => lStatus.Text = text;

    private sealed class BackupListItem
    {
        public BackupFile File;
        public DateTime Time;

        public BackupListItem(BackupFile file, DateTime time)
        {
            File = file;
            Time = time;
        }

        public override string ToString() =>
            $"{File.DeviceType} block{File.DeviceBlock} | {Time:dd.MM.yyyy HH:mm} | {File.Uuid} | секций: {File.Sections.Count}";
    }
}
