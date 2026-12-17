using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using AdlpLib.Core;
using AdlpLib.Core.Modules.Types;
using AdlpLib.Fw;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpdsConfig.Controls;

namespace AdlpdsConfig;

internal sealed class fFirmware : Window
{
    private readonly AdlpdsService mSvc;
    private readonly Device mDevice;

    private AdlFirmwareFile? mFirmware = null;
    private FirmwaredDevice? mFwDev = null;
    private bool mDone = false;

    private FirmwaredDevice? mProbeDev = null;
    private DateTime mProbeStart;
    private bool mProbeDone = false;

    /// <summary>Тип устройства (из DETECT idx 0; пока не определён — из сканирования)</summary>
    private string mDeviceType = "";

    private readonly DispatcherTimer tPoll = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private readonly TextBlock lInfo = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock lType = new() { FontWeight = Avalonia.Media.FontWeight.Bold };
    private readonly ListBox lbFiles = new() { MinHeight = 120 };
    private readonly Button bOpen = new() { Content = "Открыть…", MinWidth = 110 };
    private readonly Button bRefresh = new() { Content = "Обновить", MinWidth = 110 };
    private readonly TextBlock lFwInfo = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 120 };
    private readonly ProgressBar pbProgress = new() { Minimum = 0, Maximum = 100, Height = 20 };
    private readonly TextBlock lState = new();
    private readonly Button bFirmware = new() { Content = "Прошить", MinWidth = 110 };
    private readonly Button bClose = new() { Content = "Закрыть", MinWidth = 110 };
    private readonly TextBlock lStatus = new() { Foreground = Avalonia.Media.Brushes.DimGray, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public fFirmware(AdlpdsService svc, Device device)
    {
        mSvc = svc;
        mDevice = device;

        mDeviceType = device.Name;

        Title = $"Прошивка: {device.Name} block {device.Block}";
        Width = 760;
        Height = 640;
        MinWidth = 640;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        lInfo.Text = $"{device.Name} block {device.Block}   IP={device.Endpoint?.Address}   UUID={device.Uuid}";
        lType.Text = $"Тип: {mDeviceType}";

        BuildLayout();
        UpdateButtons();

        Opened += (_, _) => OnLoaded();
        Closed += (_, _) => tPoll.Stop();
    }

    private void BuildLayout()
    {
        var fileButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        fileButtons.Children.Add(bOpen);
        fileButtons.Children.Add(bRefresh);

        var filePanel = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(fileButtons, Dock.Bottom);
        fileButtons.Margin = new Thickness(0, 8, 0, 0);
        filePanel.Children.Add(fileButtons);
        filePanel.Children.Add(lbFiles);

        var groupFile = new Border
        {
            BorderBrush = Avalonia.Media.Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Файл прошивки (.adlfw) или спека (.yaml/.yml)", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(10, 8, 10, 0) },
                    filePanel
                }
            }
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(bFirmware);
        buttons.Children.Add(bClose);

        var root = new StackPanel { Margin = new Thickness(12), Spacing = 10 };
        root.Children.Add(lInfo);
        root.Children.Add(lType);
        root.Children.Add(groupFile);
        root.Children.Add(lFwInfo);
        root.Children.Add(pbProgress);
        root.Children.Add(lState);
        root.Children.Add(buttons);
        root.Children.Add(lStatus);
        Content = new ScrollViewer { Content = root };

        bOpen.Click += async (_, _) => await OpenAsync();
        bRefresh.Click += (_, _) => RefreshFiles();
        bClose.Click += (_, _) => Close();
        bFirmware.Click += async (_, _) => await FirmwareAsync();
        lbFiles.SelectionChanged += (_, _) => FilesSelectionChanged();
        tPoll.Tick += (_, _) => PollTick();
    }

    private sealed class FirmwareListItem
    {
        public string FileName;
        public AdlFirmwareFile? File;
        public string Type;

        public FirmwareListItem(string fileName, AdlFirmwareFile? file, string type = "")
        {
            FileName = fileName;
            File = file;
            Type = type;
        }

        public override string ToString()
        {
            if(File != null)
                return $"{File.DeviceType} {File.SoftwareVersion} | {Path.GetFileName(FileName)}";
            if(Type.Length > 0)
                return $"{Type} | {Path.GetFileName(FileName)}";
            return Path.GetFileName(FileName);
        }
    }

    private bool TypeMatches(string? type)
    {
        if(string.IsNullOrWhiteSpace(mDeviceType))
            return true;
        if(string.IsNullOrWhiteSpace(type))
            return false;
        return string.Equals(type.Trim(), mDeviceType.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private void OnLoaded()
    {
        Directory.CreateDirectory(AdlpdsService.FirmwareDir);
        RefreshFiles();
        tPoll.Start();

        // Определим тип устройства через DETECT (idx 0 — тип, 1 — версия ПО, 2 — производитель)
        mProbeDev = mSvc.ProbeFirmwareDevice(mDevice);
        mProbeStart = DateTime.Now;
    }

    private void UpdateProbe()
    {
        if(mProbeDev == null || mProbeDone)
            return;

        var type = mProbeDev.DeviceName;
        if(type != null && (DateTime.Now - mProbeStart).TotalMilliseconds > 300)
        {
            mProbeDone = true;
            mDeviceType = type;
            lType.Text = $"Тип: {mDeviceType}";
            SetStatus($"Тип устройства: {mDeviceType}, ПО: {mProbeDev.DeviceVersion}, производитель: {mProbeDev.DeviceManufacturer}");
            RefreshFiles();
        }
        else if((DateTime.Now - mProbeStart).TotalSeconds > 35)
        {
            // Устройство не ответило на DETECT — остаёмся на типе из сканирования
            mProbeDone = true;
            SetStatus("Не удалось определить тип с устройства; используется тип из сканирования.");
        }
    }

    private void RefreshFiles()
    {
        var items = new List<FirmwareListItem>();
        var dir = AdlpdsService.FirmwareDir;
        if(Directory.Exists(dir))
        {
            foreach(var f in Directory.GetFiles(dir, "*.adlfw"))
            {
                var file = mSvc.LoadFirmwareFile(f);
                if(file != null && TypeMatches(file.DeviceType))
                    items.Add(new FirmwareListItem(f, file));
            }
            foreach(var pattern in new[] { "*.yaml", "*.yml" })
            {
                foreach(var f in Directory.GetFiles(dir, pattern))
                {
                    string type;
                    try { type = AdlFirmwareSpec.Load(f, out _).DeviceType; }
                    catch { continue; }
                    if(TypeMatches(type))
                        items.Add(new FirmwareListItem(f, null, type));
                }
            }
        }

        lbFiles.ItemsSource = items;

        if(items.Count == 0)
            SetStatus($"Нет прошивок для типа «{mDeviceType}» в каталоге firmware.");

        UpdateButtons();
    }

    private void FilesSelectionChanged()
    {
        if(lbFiles.SelectedItem is FirmwareListItem item)
        {
            mFirmware = item.File ?? mSvc.LoadFirmwareAny(item.FileName);
            ShowFirmware(item.FileName);
        }
        UpdateButtons();
    }

    private async Task OpenAsync()
    {
        var file = await FileDialogs.OpenFile(this, "Открыть файл прошивки",
            FileDialogs.Type("Прошивка", "*.adlfw"),
            FileDialogs.Type("Спека", "*.yaml", "*.yml"),
            FileDialogs.All);
        if(file == null)
            return;

        string? path = FileDialogs.LocalPath(file);
        if(path == null)
        {
            await Dialogs.Message(this, "Выбранный файл недоступен как локальный путь.", Title ?? "");
            return;
        }

        var fw = mSvc.LoadFirmwareAny(path);
        if(fw == null)
        {
            await Dialogs.Message(this, "Не удалось прочитать файл прошивки.", Title ?? "");
            return;
        }

        if(!TypeMatches(fw.DeviceType))
        {
            await Dialogs.Message(this, $"Тип прошивки «{fw.DeviceType}» не соответствует устройству «{mDeviceType}».", Title ?? "");
            return;
        }

        mFirmware = fw;
        ShowFirmware(path);
        UpdateButtons();
    }

    private void ShowFirmware(string fileName)
    {
        if(mFirmware == null)
        {
            SetStatus("Файл не загружен.");
            lFwInfo.Text = "";
            return;
        }

        lFwInfo.Text =
            $"Тип: {mFirmware.DeviceType}\r\n" +
            $"Ядро: {mFirmware.KernelVersion}\r\n" +
            $"ПО: {mFirmware.SoftwareVersion}\r\n" +
            $"Сборка: {mFirmware.BuildDate:dd.MM.yyyy HH:mm}\r\n" +
            $"Размер: {mFirmware.Data.Length:N0} байт\r\n" +
            $"Описание: {mFirmware.Description}\r\n" +
            $"Комментарий: {mFirmware.Comment}\r\n" +
            $"Файл: {Path.GetFileName(fileName)}";

        SetStatus("Выбран файл: " + Path.GetFileName(fileName));
    }

    private async Task FirmwareAsync()
    {
        if(mFirmware == null)
            return;
        if(mFwDev != null && !mDone)
        {
            SetStatus("Прошивка уже идёт.");
            return;
        }

        var fw = mSvc.FirmwareDevice(mDevice, mFirmware);
        if(fw == null)
        {
            await Dialogs.Message(this, "Не удалось начать прошивку: устройство уже прошивается или недоступно.", Title ?? "");
            return;
        }

        mFwDev = fw;
        mDone = false;
        pbProgress.Value = 0;
        lState.Text = "Запрос прошивки отправлен.";
        UpdateButtons();
    }

    private void PollTick()
    {
        UpdateProbe();

        if(mFwDev == null)
        {
            UpdateButtons();
            return;
        }

        if(mDone)
        {
            UpdateButtons();
            return;
        }

        if(!mFwDev.IsCompleted())
        {
            pbProgress.Value = mFwDev.ProgressPercent;
            lState.Text = $"{mFwDev.StateText}  [{mFwDev.CompleteBytes:N0} / {mFwDev.DataLength:N0}]";
            return;
        }

        mDone = true;
        pbProgress.Value = mFwDev.ProgressPercent;

        if(mFwDev.IsCompletedOk())
        {
            pbProgress.Value = 100;
            lState.Text = "Прошивка успешно завершена.";
            SetStatus("Готово.");
        }
        else
        {
            lState.Text = "Прошивка завершилась с ошибкой.";
            SetStatus("Ошибка. См. консоль.");
        }

        UpdateButtons();
    }

    private bool IsBusy => mFwDev != null && !mDone;

    private void UpdateButtons()
    {
        bFirmware.IsEnabled = mFirmware != null && !IsBusy;
        bOpen.IsEnabled = !IsBusy;
        bRefresh.IsEnabled = !IsBusy;
    }

    private void SetStatus(string text) => lStatus.Text = text;
}
