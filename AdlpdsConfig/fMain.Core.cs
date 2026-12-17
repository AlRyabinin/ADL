using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using AdlpdsConfig.Controls;
using AdlpdsConfig.Controls.Database;
using AdlpdsConfig.Controls.DevicesGroup;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.Core;
using AdlpLib.Devices;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Models.DevicesGroup;

namespace AdlpdsConfig;

/// <summary>Строка списка найденных устройств (замена ListViewItem с подэлементами).</summary>
public sealed class DeviceListRow : INotifyPropertyChanged
{
    private string _type = "", _ip = "", _uuid = "", _preset = "", _backup = "";
    private int _block;

    /// <summary>Идентификатор устройства (EndpointKey) — аналог ListViewItem.Tag.</summary>
    public string Key { get; init; } = "";

    public string Type { get => _type; set => Set(ref _type, value, nameof(Type)); }
    public int Block { get => _block; set { if(_block != value) { _block = value; Raise(nameof(Block)); } } }
    public string Ip { get => _ip; set => Set(ref _ip, value, nameof(Ip)); }
    public string Uuid { get => _uuid; set => Set(ref _uuid, value, nameof(Uuid)); }
    public string Preset { get => _preset; set => Set(ref _preset, value, nameof(Preset)); }
    public string Backup { get => _backup; set => Set(ref _backup, value, nameof(Backup)); }

    private void Set(ref string field, string value, string name)
    {
        if(field == value) return;
        field = value;
        Raise(name);
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class fMain : Window
{
    private Service.AdlpdsService Svc = null!;

    /// <summary>
    /// Кэш поддержки бэкапа по ключу устройства (итог автопробы).
    /// Yes/No запоминаются, пока устройство живо; перепроба — только по явному действию пользователя.
    /// </summary>
    private readonly Dictionary<string, bool> mBackupSupport = new();

    /// <summary>Устройства, для которых автопроба бэкапа уже запущена (повторно не стартуем)</summary>
    private readonly HashSet<string> mBackupProbed = new();

    /// <summary>Активная база конфигураций (пресеты устройств); null — не выбрана</summary>
    private IDeviceConfigStore? Store;

    /// <summary>
    /// Ключ хранилища (DbKey), под которым строка списка была создана.
    /// При смене UUID устройства пресеты переносятся на новый ключ.
    /// </summary>
    private readonly Dictionary<string, Guid> mRowDbKey = new();

    private readonly AppConfig _appConfig = AppConfigService.Load();

    private DeviceConfigRepository? _repo;

    private DevicesGroupRepository? _devicesGroupRepository;

    private readonly ObservableCollection<DeviceListRow> _rows = new();

    private readonly DispatcherTimer tTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private bool _closed;

    public fMain()
    {
        InitializeComponent();

        if(Design.IsDesignMode)
            return;

        lDevices.ItemsSource = _rows;

        miSetMac.IsEnabled = false;
        miSetNet.IsEnabled = false;
        miSetName.IsEnabled = false;
        miSetUuid.IsEnabled = false;
        miBackup.IsEnabled = false;
        miFirmware.IsEnabled = false;
        miMulticastConfiguration.IsEnabled = false;

        WireEvents();

        // Выбор интерфейса — модальный диалог, а конструктор в Avalonia не может ждать,
        // поэтому службу запускаем сразу после показа окна.
        Opened += async (_, _) => await OnOpenedAsync();
    }

    /// <summary>async void-обёртка: исключение показывается пользователю, а не роняет приложение.</summary>
    private async void Safe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch(Exception ex)
        {
            await Dialogs.Message(this, ex.GetBaseException().Message, "Ошибка");
        }
    }

    private Task Info(string text, string caption = "") => Dialogs.Message(this, text, caption);

    private async Task InitServiceAsync()
    {
        var args = Environment.GetCommandLineArgs();
        var cfgArgs = (args.Length > 1) ? args.Skip(1).ToArray() : Array.Empty<string>();

        Network.NetworkInterface? NI = null;
        try
        {
            var cfg = AdlpLib.Configuration.Configurations.Load(cfgArgs, out _);
            NI = cfg.Network.CreateInterface();
        }
        catch(FileNotFoundException)
        {
        }

        if(NI == null)
        {
            var dlg = new fNetSelectDialog();
            if(!await dlg.ShowDialog<bool>(this))
                Environment.Exit(0);
            NI = dlg.SelectedInterface!;
        }
        var N = new Net(NI);

        Svc = new Service.AdlpdsService(N);

        tTimer.Start();
    }

    private void StopService()
    {
        tTimer.Stop();
        Svc?.Dispose();
    }

    /// <summary>Стабильный ключ устройства для базы (UUID, или детерминированный по адресу)</summary>
    private static Guid DbKey(Device d)
    {
        if(d.Uuid != Guid.Empty)
            return d.Uuid;

        using var md5 = MD5.Create();
        string src = "ADLDS-CFG:" + (d.Endpoint?.ToString() ?? "?");
        return new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes(src)));
    }

    /// <summary>Идентификатор устройства для списка: адрес уникален и стабилен, в отличие от UUID</summary>
    private static string EndpointKey(Device d) => $"{d.Endpoint}|{d.Uuid:N}|{d.Block}";

    private string? GetSelectedDeviceKey() => (lDevices.SelectedItem as DeviceListRow)?.Key;

    private Device? GetSelectedDevice()
    {
        var devKey = GetSelectedDeviceKey();
        if(devKey == null) return null;
        return Svc.GetDevices().FirstOrDefault(d => EndpointKey(d) == devKey);
    }

    private async Task SaveConfigurationToDbAsync()
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        if(_repo == null)
        {
            await Info("Нет подключения к БД конфигураций.", "Ошибка");
            return;
        }

        var dlg = new fConfSaver(Svc, device, _repo);

        if(!await dlg.ShowDialog<bool>(this))
            return;

        if(!dlg.ConfigurationLoaded)
        {
            await Info("Конфигурация не была успешно прочитана. Сохранение отменено.", "Ошибка");
            return;
        }

        var config = dlg.ResultConfig;
        if(config == null)
            return;

        try
        {
            long? existingId = await FindExistingDeviceIdAsync(config);

            if(existingId.HasValue)
            {
                var existingConfig = await _repo.LoadAsync(existingId.Value);

                config.Id = existingId.Value;

                // Не затираем имя, ранее заданное в БД.
                if(existingConfig != null && !string.IsNullOrWhiteSpace(existingConfig.Name))
                {
                    config.Name = existingConfig.Name;
                }
            }
            else if((!config.Uuid.HasValue || config.Uuid.Value == Guid.Empty) &&
                    string.IsNullOrWhiteSpace(config.Mac))
            {
                throw new InvalidOperationException("Устройство не передало UUID и MAC-адрес.");
            }

            Svc.SetNet(device, config.Ip, config.Mask, config.Gateway);

            if(!string.IsNullOrWhiteSpace(config.PkListSid))
            {
                Svc.SetSystemId(device, config.PkListSid);
            }

            if(!string.IsNullOrWhiteSpace(config.PkListUuid))
            {
                if(!Guid.TryParse(config.PkListUuid, out Guid uuid))
                {
                    throw new InvalidOperationException($"Некорректный UUID: {config.PkListUuid}");
                }

                Svc.SetUuid(device, uuid.ToString("D"));

                config.Uuid = uuid;
            }

            bool deviceSaved = await WriteConfigurationToDeviceAsync(device, config);

            if(!deviceSaved)
            {
                throw new InvalidOperationException("Устройство не подтвердило запись конфигурации.");
            }

            long savedId = await _repo.SaveAsync(config);

            await Info(
                $"Конфигурация успешно записана на устройство и сохранена в БД.\n\nID записи: {savedId}",
                "Сохранение завершено");
        }
        catch(Exception ex)
        {
            await Info($"Ошибка сохранения:\n{ex.GetBaseException().Message}", "Ошибка");
        }
    }

    private async Task<long?> FindExistingDeviceIdAsync(DeviceConfigDtoBase config)
    {
        if(_repo == null)
            return null;

        if(!string.IsNullOrWhiteSpace(config.PkListUuid))
        {
            long? id = await _repo.FindDeviceIdByListUuidAndBlockAsync(config.PkListUuid, config.Block);

            if(id.HasValue)
                return id;
        }

        if(!string.IsNullOrWhiteSpace(config.Mac))
        {
            string configType = DeviceConfigRepository.ConfigTypeOf(config);

            var matches = (await _repo.GetAllHeadersAsync())
                .Where(x =>
                    x.Block == config.Block &&
                    string.Equals(x.ConfigType, configType, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.Mac, config.Mac.Trim(), StringComparison.OrdinalIgnoreCase))
                .Take(2)
                .ToList();

            if(matches.Count > 1)
                throw new InvalidOperationException($"Найдено несколько устройств с MAC {config.Mac}.");

            if(matches.Count == 1)
                return matches[0].Id;
        }

        return null;
    }

    private void UpdateDatabaseSaveButton()
    {
        if(_closed)
            return;

        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(UpdateDatabaseSaveButton);
            return;
        }

        miSaveConfigurationToDb.IsEnabled = _repo != null;
    }

    private void DevicesSelectionChanged()
    {
        var enabled = lDevices.SelectedItem != null;
        miSaveConfiguration.IsEnabled = enabled;
        miLoadConfiguration.IsEnabled = enabled;
        miSetMac.IsEnabled = enabled;
        miSetNet.IsEnabled = enabled;
        miSetName.IsEnabled = enabled;
        miSetUuid.IsEnabled = enabled;
        miFirmware.IsEnabled = enabled;
        miMulticastConfiguration.IsEnabled = enabled;
        UpdateBackupButton();
    }

    private void UpdateBackupButton()
    {
        if(_closed)
            return;

        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(UpdateBackupButton);
            return;
        }

        var devKey = GetSelectedDeviceKey();

        miBackup.IsEnabled = devKey != null &&
            mBackupSupport.TryGetValue(devKey, out bool supported) &&
            supported;
    }

    private async Task SaveConfigurationAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        var dlg = new fConfSaver(Svc, device);

        if(!await dlg.ShowDialog<bool>(this))
            return;

        var configData = dlg.ResultConfig;
        if(configData == null) return;

        string jsonString = JsonSerializer.Serialize<DeviceConfigDtoBase>(configData, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

        string deviceName = device.Name ?? "Device";
        var file = await FileDialogs.SaveFile(this, "Сохранить конфигурацию",
            $"Config_{deviceName}_{DateTime.Now:yyyyMMdd_HHmmss}.json", "json",
            FileDialogs.Type("JSON файлы", "*.json"), FileDialogs.All);
        if(file == null)
            return;

        try
        {
            await FileDialogs.WriteAllText(file, jsonString);

            await Info($"Конфигурация успешно сохранена по пути:\n{FileDialogs.LocalPath(file) ?? file.Name}", "Успех");
        }
        catch(Exception ex)
        {
            await Info($"Ошибка при сохранении файла:\n{ex.Message}", "Ошибка");
        }
    }
}
