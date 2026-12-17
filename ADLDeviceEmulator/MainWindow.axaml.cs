using System.Collections.ObjectModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ADLDeviceEmulator.Models;
using ADLDeviceEmulator.Runtime;

namespace ADLDeviceEmulator;

public sealed partial class MainWindow : Window
{
    private readonly ObservableCollection<DeviceRow> _devices = new();
    private readonly Dictionary<VirtualDeviceConfig, VirtualDeviceServer> _servers = new();
    private readonly object _saveLock = new();
    private readonly string _configPath = ResolveConfigPath();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public MainWindow()
    {
        InitializeComponent();

        // Не запускаем сеть и не читаем devices.json в предпросмотре XAML-дизайнера.
        if(Design.IsDesignMode)
            return;

        _grid.ItemsSource = _devices;
        WireEvents();

        LoadNetworkAddresses();
        LoadOrCreateDefaults();
        UpdateButtons();
    }

    /// <summary>
    /// devices.json лежит рядом с приложением, если файл там уже есть (совместимость со старой версией),
    /// иначе — в каталоге конфигурации пользователя (~/.config/ADLDeviceEmulator в Ubuntu):
    /// каталог установки на Linux обычно недоступен для записи.
    /// </summary>
    private static string ResolveConfigPath()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "devices.json");
        if(File.Exists(local))
            return local;

        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ADLDeviceEmulator");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "devices.json");
        }
        catch
        {
            return local;
        }
    }

    private void WireEvents()
    {
        createDeviceButton.Click += (_, _) => Safe(AddDeviceAsync);
        _editButton.Click += (_, _) => Safe(EditSelectedAsync);
        _partsButton.Click += (_, _) => Safe(EditSelectedPartsAsync);
        _deleteButton.Click += (_, _) => Safe(RemoveSelectedAsync);
        demoSetButton.Click += (_, _) => Safe(LoadDemoSetAsync);
        loadButton.Click += (_, _) => Safe(LoadConfigFromFileAsync);
        saveButton.Click += (_, _) => SaveConfigToFile();
        _startSelectedButton.Click += (_, _) => Safe(StartSelectedDeviceAsync);
        _stopSelectedButton.Click += (_, _) => Safe(StopSelectedDeviceAsync);
        _startAllButton.Click += (_, _) => Safe(StartDevicesAsync);
        _stopAllButton.Click += (_, _) => Safe(StopDevicesAsync);

        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _grid.DoubleTapped += (_, e) =>
        {
            // Двойной щелчок только по строке (не по заголовку колонки).
            if(e.Source is Avalonia.Visual visual &&
               visual.GetSelfAndVisualAncestors().OfType<DataGridRow>().Any())
                Safe(EditSelectedAsync);
        };
    }

    /// <summary>async void-обёртка: исключение попадает в журнал, а не роняет приложение.</summary>
    private async void Safe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch(Exception ex)
        {
            AppendLog($"Ошибка: {ex.Message}");
        }
    }

    private void ShowMessage(string message) => _ = Dialogs.MessageAsync(this, Title, message);

    private IEnumerable<VirtualDeviceConfig> Configs => _devices.Select(x => x.Config);

    private void LoadNetworkAddresses()
    {
        var choices = new List<NetworkAddressChoice>();
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if(nic.OperationalStatus != OperationalStatus.Up) continue;
            foreach(var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if(unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                choices.Add(new NetworkAddressChoice(nic.Name, unicast.Address));
            }
        }
        if(choices.Count == 0)
            choices.Add(new NetworkAddressChoice("Loopback", IPAddress.Loopback));

        var distinct = choices.DistinctBy(x => x.Address.ToString()).ToList();
        _bindAddress.ItemsSource = distinct;

        int preferred = distinct.FindIndex(x => !IPAddress.IsLoopback(x.Address));
        if(preferred < 0) preferred = 0;
        _bindAddress.SelectedIndex = Math.Max(0, preferred);
    }

    private IPAddress SelectedBindAddress =>
        (_bindAddress.SelectedItem as NetworkAddressChoice)?.Address ?? IPAddress.Loopback;

    private void LoadOrCreateDefaults()
    {
        if(File.Exists(_configPath))
        {
            try
            {
                var rows = JsonSerializer.Deserialize<List<VirtualDeviceConfig>>(File.ReadAllText(_configPath), JsonOptions);
                if(rows != null)
                {
                    foreach(var row in rows)
                    {
                        row.EnsurePartsInitialized();
                        _devices.Add(new DeviceRow(row));
                    }
                    if(rows.Count > 0) return;
                }
            }
            catch(Exception ex)
            {
                AppendLog($"Не удалось загрузить {_configPath}: {ex.Message}");
            }
        }
        foreach(var row in VirtualDeviceConfig.CreateDemoSet(SelectedBindAddress.ToString()))
        {
            row.EnsurePartsInitialized();
            _devices.Add(new DeviceRow(row));
        }
    }

    private async Task AddDeviceAsync()
    {
        int port = GetNextPort();
        var config = new VirtualDeviceConfig
        {
            Type = "IKB",
            DeviceName = "ADL virtual device",
            Uuid = Guid.NewGuid(),
            Block = 1,
            Port = port,
            IpAddress = SelectedBindAddress.ToString(),
            Mask = "255.255.255.0",
            Gateway = SelectedBindAddress.ToString(),
            ChannelIndexes = "100,101,102"
        };

        var dialog = new DeviceEditorWindow(config, isNew: true);
        if(!await dialog.ShowDialog<bool>(this)) return;
        if(!ValidateUniqueIdentityAndPort(dialog.Result, null)) return;

        _devices.Add(new DeviceRow(dialog.Result));
        AppendLog($"Создано устройство: {dialog.Result.Display} UUID={dialog.Result.Uuid}");
        if(dialog.Result.Enabled && _servers.Count > 0)
            TryStartDevice(dialog.Result);
        SaveConfigToFile();
        UpdateButtons();
        RefreshGrid();
    }

    private async Task EditSelectedAsync()
    {
        var row = GetSelectedRow();
        if(row == null) return;
        var selected = row.Config;

        bool wasRunning = _servers.ContainsKey(selected);
        var dialog = new DeviceEditorWindow(selected, isNew: false);
        if(!await dialog.ShowDialog<bool>(this)) return;
        var updated = dialog.Result;
        if(!ValidateUniqueIdentityAndPort(updated, selected)) return;

        if(wasRunning)
            await StopDeviceAsync(selected);

        row.Replace(updated);
        AppendLog($"Изменено устройство: {updated.Display} UUID={updated.Uuid}");
        if(updated.Enabled && (wasRunning || _servers.Count > 0))
            TryStartDevice(updated);
        SaveConfigToFile();
        UpdateButtons();
        RefreshGrid();
    }

    private async Task EditSelectedPartsAsync()
    {
        var selected = GetSelectedDevice();
        if(selected == null) return;

        bool wasRunning = _servers.ContainsKey(selected);
        var dialog = new DevicePartsWindow(selected);
        if(!await dialog.ShowDialog<bool>(this))
            return;

        selected.SyncLegacyChannelIndexes();
        if(wasRunning)
        {
            // Перезапуск применяет новые параметры и заново вступает в IGMP-группы.
            await StopDeviceAsync(selected);
            if(selected.Enabled)
                TryStartDevice(selected);
        }

        SaveConfigToFile();
        RefreshGrid();
        AppendLog($"Обновлён состав виртуального устройства: {selected.Display}");
    }

    private async Task RemoveSelectedAsync()
    {
        var row = GetSelectedRow();
        if(row == null) return;
        var selected = row.Config;

        bool yes = await Dialogs.ConfirmAsync(this, Title,
            $"Удалить виртуальное устройство?\n\n{selected.Display}\nUUID: {selected.Uuid}");
        if(!yes) return;

        await StopDeviceAsync(selected);
        _devices.Remove(row);
        AppendLog($"Удалено устройство: {selected.Display} UUID={selected.Uuid}");
        SaveConfigToFile();
        UpdateButtons();
    }

    private async Task LoadDemoSetAsync()
    {
        if(_servers.Count > 0)
        {
            bool yes = await Dialogs.ConfirmAsync(this, Title,
                "Заменить список устройств демонстрационным набором? Запущенные виртуальные устройства будут остановлены.");
            if(!yes) return;
            await StopDevicesAsync();
        }

        _devices.Clear();
        foreach(var row in VirtualDeviceConfig.CreateDemoSet(SelectedBindAddress.ToString()))
        {
            row.EnsurePartsInitialized();
            _devices.Add(new DeviceRow(row));
        }
        AppendLog("Загружен демонстрационный набор: IKB, PU, PU24, INDIGATE.");
        SaveConfigToFile();
        UpdateButtons();
    }

    private async Task LoadConfigFromFileAsync()
    {
        if(_servers.Count > 0)
        {
            await Dialogs.MessageAsync(this, Title, "Перед загрузкой файла останови все устройства.");
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Загрузить конфигурацию устройств",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } },
                FilePickerFileTypes.All
            }
        });
        if(files.Count == 0) return;

        try
        {
            string json;
            await using(var stream = await files[0].OpenReadAsync())
            using(var reader = new StreamReader(stream))
                json = await reader.ReadToEndAsync();

            var rows = JsonSerializer.Deserialize<List<VirtualDeviceConfig>>(json, JsonOptions)
                ?? new List<VirtualDeviceConfig>();
            if(!ValidateConfigurationSet(rows, showMessage: true)) return;

            _devices.Clear();
            foreach(var row in rows)
            {
                row.EnsurePartsInitialized();
                _devices.Add(new DeviceRow(row));
            }
            AppendLog($"Загружено устройств: {_devices.Count} из {files[0].Name}");
            SaveConfigToFile();
            UpdateButtons();
        }
        catch(Exception ex)
        {
            await Dialogs.MessageAsync(this, "Ошибка загрузки", ex.Message);
        }
    }

    private void SaveConfigToFile()
    {
        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(SaveConfigToFile);
            return;
        }

        try
        {
            var snapshot = Configs.ToList();
            lock(_saveLock)
                File.WriteAllText(_configPath, JsonSerializer.Serialize(snapshot, JsonOptions));
        }
        catch(Exception ex)
        {
            AppendLog($"Ошибка сохранения конфигурации: {ex.Message}");
        }
    }

    private Task StartDevicesAsync()
    {
        var enabled = Configs.Where(x => x.Enabled && !_servers.ContainsKey(x)).ToList();
        if(enabled.Count == 0)
        {
            AppendLog("Нет остановленных включённых устройств для запуска.");
            return Task.CompletedTask;
        }
        if(!ValidateConfigurationSet(Configs.ToList(), showMessage: true)) return Task.CompletedTask;
        if(!TryGetStatusTarget(out var target)) return Task.CompletedTask;

        int started = 0;
        foreach(var config in enabled)
        {
            if(TryStartDevice(config, target)) started++;
        }
        UpdateButtons();
        RefreshGrid();
        _status.Text = $"Запущено устройств: {_servers.Count}; добавлено при запуске: {started}. STATUS -> {target}.";
        SaveConfigToFile();
        return Task.CompletedTask;
    }

    private Task StartSelectedDeviceAsync()
    {
        var selected = GetSelectedDevice();
        if(selected == null) return Task.CompletedTask;
        selected.Enabled = true;
        if(!ValidateUniqueIdentityAndPort(selected, selected)) return Task.CompletedTask;
        if(!TryGetStatusTarget(out var target)) return Task.CompletedTask;
        if(TryStartDevice(selected, target))
        {
            SaveConfigToFile();
            UpdateButtons();
            RefreshGrid();
        }
        return Task.CompletedTask;
    }

    private async Task StopSelectedDeviceAsync()
    {
        var selected = GetSelectedDevice();
        if(selected == null) return;
        await StopDeviceAsync(selected);
        UpdateButtons();
        RefreshGrid();
    }

    private async Task StopDevicesAsync()
    {
        foreach(var config in _servers.Keys.ToArray())
            await StopDeviceAsync(config);
        UpdateButtons();
        RefreshGrid();
        _status.Text = "Все виртуальные устройства остановлены.";
    }

    private bool TryStartDevice(VirtualDeviceConfig config, IPEndPoint? target = null)
    {
        if(_servers.ContainsKey(config)) return true;
        if(!ValidateUniqueIdentityAndPort(config, config)) return false;
        if(target is null)
        {
            if(!TryGetStatusTarget(out var resolvedTarget)) return false;
            target = resolvedTarget;
        }

        try
        {
            var server = new VirtualDeviceServer(config, SelectedBindAddress, target);
            server.Log += AppendLog;
            server.ConfigurationChanged += HandleServerConfigurationChanged;
            server.Start();
            _servers.Add(config, server);
            UpdateButtons();
            RefreshGrid();
            return true;
        }
        catch(Exception ex)
        {
            AppendLog($"Не удалось запустить {config.Display}: {ex.Message}");
            ShowMessage($"Не удалось запустить устройство {config.Display}. Проверь порт и сетевой интерфейс.\n\n{ex.Message}");
            return false;
        }
    }

    private async Task StopDeviceAsync(VirtualDeviceConfig config)
    {
        if(!_servers.Remove(config, out var server)) return;
        server.Log -= AppendLog;
        server.ConfigurationChanged -= HandleServerConfigurationChanged;
        await server.DisposeAsync();
        UpdateButtons();
        RefreshGrid();
    }

    private void HandleServerConfigurationChanged(VirtualDeviceConfig config) =>
        // Событие приходит из сетевого потока сервера — переходим в UI-поток.
        Dispatcher.UIThread.Post(() =>
        {
            SaveConfigToFile();
            RefreshGrid();
        });

    private bool TryGetStatusTarget(out IPEndPoint target)
    {
        int port = (int)(_targetPort.Value ?? 20000);
        target = new IPEndPoint(IPAddress.Loopback, port);
        if(!IPAddress.TryParse(_targetAddress.Text?.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            ShowMessage("Укажи корректный IPv4-адрес назначения STATUS.");
            return false;
        }
        target = new IPEndPoint(ip, port);
        return true;
    }

    private bool ValidateConfigurationSet(IReadOnlyCollection<VirtualDeviceConfig> configs, bool showMessage)
    {
        var all = configs.ToList();
        string? error = null;
        if(all.Any(x => string.IsNullOrWhiteSpace(x.Type) || x.Type.Length > 8))
            error = "Тип устройства должен содержать от 1 до 8 символов.";
        else if(all.Any(x => x.Block < 0 || x.Block > ushort.MaxValue || x.Port < 1 || x.Port > 65535))
            error = "Проверь значения Block и UDP-порта.";
        else if(all.Any(x => x.Uuid == Guid.Empty))
            error = "У каждого устройства должен быть ненулевой UUID.";
        else if(all.GroupBy(x => x.Port).Any(g => g.Count() > 1))
            error = "UDP-порты виртуальных устройств должны быть разными.";
        else if(all.GroupBy(x => (x.Uuid, x.Block)).Any(g => g.Count() > 1))
            error = "Пара UUID + Block должна быть уникальной для каждого виртуального устройства.";

        if(error == null) return true;
        AppendLog($"Проверка конфигурации: {error}");
        if(showMessage)
            ShowMessage(error);
        return false;
    }

    private bool ValidateUniqueIdentityAndPort(VirtualDeviceConfig candidate, VirtualDeviceConfig? ignore)
    {
        foreach(var other in Configs)
        {
            if(ReferenceEquals(other, ignore)) continue;
            if(other.Port == candidate.Port)
            {
                ShowMessage($"UDP-порт {candidate.Port} уже назначен устройству {other.Display}.");
                return false;
            }
            if(other.Uuid == candidate.Uuid && other.Block == candidate.Block)
            {
                ShowMessage($"UUID + Block уже используются устройством {other.Display}.");
                return false;
            }
        }
        return true;
    }

    private int GetNextPort()
    {
        var used = Configs.Select(x => x.Port).ToHashSet();
        int port = 21001;
        while(used.Contains(port) && port < 65535) port++;
        return port;
    }

    private DeviceRow? GetSelectedRow() => _grid.SelectedItem as DeviceRow;

    private VirtualDeviceConfig? GetSelectedDevice() => GetSelectedRow()?.Config;

    private void RefreshGrid()
    {
        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(RefreshGrid);
            return;
        }

        foreach(var row in _devices)
        {
            row.IsRunning = _servers.ContainsKey(row.Config);
            row.Refresh();
        }
    }

    private void UpdateButtons()
    {
        var selectedDevice = GetSelectedDevice();
        bool selected = selectedDevice != null;
        bool selectedRunning = selected && _servers.ContainsKey(selectedDevice!);
        bool anyRunning = _servers.Count > 0;
        bool hasEnabledStopped = Configs.Any(x => x.Enabled && !_servers.ContainsKey(x));

        _editButton.IsEnabled = selected;
        _partsButton.IsEnabled = selected;
        _deleteButton.IsEnabled = selected;
        _startSelectedButton.IsEnabled = selected && !selectedRunning;
        _stopSelectedButton.IsEnabled = selectedRunning;
        _startAllButton.IsEnabled = hasEnabledStopped;
        _stopAllButton.IsEnabled = anyRunning;
        _bindAddress.IsEnabled = !anyRunning;
        _targetAddress.IsEnabled = !anyRunning;
        _targetPort.IsEnabled = !anyRunning;
        _status.Text = $"В списке: {_devices.Count}; запущено: {_servers.Count}.";
    }

    private void AppendLog(string message)
    {
        // Сообщения приходят из сетевых потоков устройств.
        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => AppendLog(message));
            return;
        }

        string text = (_log.Text ?? string.Empty) + $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}";
        if(text.Length > 250_000)
            text = text[^150_000..];
        _log.Text = text;
        _log.CaretIndex = text.Length; // прокрутка к последней строке
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        foreach(var server in _servers.Values.ToArray())
        {
            server.Log -= AppendLog;
            server.ConfigurationChanged -= HandleServerConfigurationChanged;
            _ = server.DisposeAsync();
        }
        _servers.Clear();
        base.OnClosing(e);
    }

    private sealed record NetworkAddressChoice(string InterfaceName, IPAddress Address)
    {
        public override string ToString() => $"{InterfaceName} — {Address}";
    }
}
