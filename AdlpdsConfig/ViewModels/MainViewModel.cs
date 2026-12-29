using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Avalonia.Threading;
using AdlpdsConfig.Controls;
using AdlpdsConfig.Controls.Database;
using AdlpdsConfig.Controls.DevicesGroup;
using AdlpdsConfig.Infrastructure;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.Core;
using AdlpLib.Devices;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Models.DevicesGroup;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>
/// Главное окно конфигуратора: список найденных устройств, база конфигураций,
/// запуск редакторов и диалогов. Окна ViewModel не создаёт — всё идёт через <see cref="IDialogService"/>.
/// </summary>
internal sealed partial class MainViewModel : ViewModelBase
{
    private AdlpdsService _svc = null!;

    /// <summary>
    /// Кэш поддержки бэкапа по ключу устройства (итог автопробы).
    /// Yes/No запоминаются, пока устройство живо; перепроба — только по явному действию пользователя.
    /// </summary>
    private readonly Dictionary<string, bool> _backupSupport = new();

    /// <summary>Устройства, для которых автопроба бэкапа уже запущена (повторно не стартуем).</summary>
    private readonly HashSet<string> _backupProbed = new();

    /// <summary>
    /// Ключ хранилища (DbKey), под которым строка списка была создана.
    /// При смене UUID устройства пресеты переносятся на новый ключ.
    /// </summary>
    private readonly Dictionary<string, Guid> _rowDbKey = new();

    private readonly AppConfig _appConfig = AppConfigService.Load();
    private DevicesGroupRepository? _devicesGroupRepository;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    /// <summary>Активная база конфигураций (пресеты устройств); null — не выбрана.</summary>
    private IDeviceConfigStore? _store;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanBackup))]
    private DeviceRowViewModel? _selectedDevice;

    [ObservableProperty]
    private string _databasePath = "База не выбрана";

    [ObservableProperty]
    private string _deviceCountText = "Devices: 0";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSaveToDb))]
    private DeviceConfigRepository? _repo;

    public MainViewModel(IDialogService dialogs) : base(dialogs)
    {
        _timer.Tick += (_, _) => TimerTick();
    }

    public override string Title => "ADLPDS Configurator";

    /// <summary>Строки обнаруженных устройств.</summary>
    public ObservableCollection<DeviceRowViewModel> Devices { get; } = new();

    public bool HasSelection => SelectedDevice != null;

    public bool CanSaveToDb => Repo != null;

    public bool CanBackup =>
        SelectedDevice != null &&
        _backupSupport.TryGetValue(SelectedDevice.Key, out bool supported) &&
        supported;

    // ------------------------------------------------------------------
    // Жизненный цикл
    // ------------------------------------------------------------------

    public override async Task OnOpenedAsync()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            AppSettings.Load();

            // Выбор интерфейса — модальный диалог, поэтому службу запускаем после показа окна.
            await InitServiceAsync();
            await InitRepositoryAsync();

            var defPath = Path.Combine(AppContext.BaseDirectory, "configdb", "devices.json");
            if(_store == null && File.Exists(AppSettings.ActiveConfigDb))
                OpenDatabase(AppSettings.ActiveConfigDb);
            else if(_store == null && File.Exists(defPath))
                OpenDatabase(defPath);
        }
        catch(Exception ex)
        {
            await Info(ex.GetBaseException().Message, "Ошибка запуска");
        }
    }

    public override void OnClosed()
    {
        base.OnClosed();
        StopService();
        _store?.Dispose();
    }

    private async Task InitServiceAsync()
    {
        var args = Environment.GetCommandLineArgs();
        var cfgArgs = args.Length > 1 ? args.Skip(1).ToArray() : Array.Empty<string>();

        Network.NetworkInterface? ni = null;
        try
        {
            var cfg = AdlpLib.Configuration.Configurations.Load(cfgArgs, out _);
            ni = cfg.Network.CreateInterface();
        }
        catch(FileNotFoundException)
        {
        }

        if(ni == null)
        {
            var select = new NetSelectViewModel(Dialogs);
            if(!await Dialogs.ShowDialogAsync(select))
                Environment.Exit(0);
            ni = select.SelectedInterface!;
        }

        _svc = new AdlpdsService(new Net(ni));
        _timer.Start();
    }

    private void StopService()
    {
        _timer.Stop();
        _svc?.Dispose();
    }

    /// <summary>
    /// Пытается создать репозиторий по сохранённой конфигурации подключения и убедиться,
    /// что схема БД создана. Если конфиг ещё не сохранён — Repo остаётся null.
    /// </summary>
    private async Task InitRepositoryAsync()
    {
        try
        {
            if(!File.Exists(AppConfigService.ConfigFilePath))
            {
                Repo = null;
                return;
            }

            var cfg = AppConfigService.Load();
            var repo = new DeviceConfigRepository(AppConfigService.BuildConnectionString(cfg), cfg.DatabaseType);
            await repo.EnsureSchemaAsync();

            Repo = repo;
        }
        catch(Exception exc)
        {
            Repo = null;
            System.Diagnostics.Debug.WriteLine($"[InitRepository] {exc}");
            ShowDatabaseError(exc.Message);
        }
    }

    private void ShowDatabaseError(string message) =>
        PostToUi(() => _ = Dialogs.MessageAsync(message, "Ошибка подключения к БД"));

    // ------------------------------------------------------------------
    // Идентификаторы устройств
    // ------------------------------------------------------------------

    /// <summary>Стабильный ключ устройства для базы (UUID, или детерминированный по адресу).</summary>
    private static Guid DbKey(Device d)
    {
        if(d.Uuid != Guid.Empty)
            return d.Uuid;

        using var md5 = MD5.Create();
        string src = "ADLDS-CFG:" + (d.Endpoint?.ToString() ?? "?");
        return new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes(src)));
    }

    /// <summary>Идентификатор устройства для списка: адрес уникален и стабилен, в отличие от UUID.</summary>
    private static string EndpointKey(Device d) => $"{d.Endpoint}|{d.Uuid:N}|{d.Block}";

    private Device? GetSelectedDevice()
    {
        var key = SelectedDevice?.Key;
        if(key == null)
            return null;

        return _svc.GetDevices().FirstOrDefault(d => EndpointKey(d) == key);
    }

    // ------------------------------------------------------------------
    // Таймер: актуализация списка устройств
    // ------------------------------------------------------------------

    private void TimerTick()
    {
        if(_svc == null || IsClosed)
            return;

        var devices = _svc.GetDevices();
        DeviceCountText = $"Devices: {devices.Length}";

        var newKeys = new Dictionary<string, Device>();
        foreach(var d in devices)
        {
            var key = EndpointKey(d);
            newKeys[key] = d;

            // Авто-проба поддержки бэкапа: только один раз на устройство.
            // Дальнейшие попытки — только по явному действию пользователя («Перепроверить возможности»).
            if(!_backupProbed.Contains(key) &&
               !_backupSupport.ContainsKey(key) &&
               _svc.GetBackedupDevice(d) == null)
            {
                _svc.ProbeBackup(d);
                _backupProbed.Add(key);
            }
        }

        // Удаляем исчезнувшие устройства; уже известные убираем из newKeys.
        for(int i = Devices.Count - 1; i >= 0; i--)
        {
            var key = Devices[i].Key;
            if(!newKeys.ContainsKey(key))
            {
                _backupSupport.Remove(key);
                _backupProbed.Remove(key);
                _rowDbKey.Remove(key);
                Devices.RemoveAt(i);
            }
            else
                newKeys.Remove(key);
        }

        // Новые устройства
        foreach(var d in newKeys.Values)
        {
            string preset = _store?.GetCurrentPreset(DbKey(d))?.PresetName ?? "";
            var row = new DeviceRowViewModel
            {
                Key = EndpointKey(d),
                Type = d.Name ?? "",
                Block = d.Block,
                Ip = d.Endpoint?.Address?.ToString() ?? "",
                Uuid = d.Uuid.ToString(),
                Preset = preset,
                Backup = "…"
            };
            _rowDbKey[row.Key] = DbKey(d);
            Devices.Add(row);
        }

        // Обновляем данные строк, пресет и статус поддержки бэкапа
        foreach(var row in Devices)
        {
            var devKey = row.Key;
            var dev = devices.FirstOrDefault(ds => EndpointKey(ds) == devKey);
            if(dev == null)
                continue;

            row.Type = dev.Name ?? "";
            row.Block = dev.Block;
            row.Ip = dev.Endpoint?.Address?.ToString() ?? "";

            // При смене UUID устройства переносим его пресеты на новый идентификатор
            var dbKey = DbKey(dev);
            if(_rowDbKey.TryGetValue(devKey, out var rowDbKey) && rowDbKey != dbKey)
            {
                _store?.MoveDevicePresets(rowDbKey, dbKey);
                _rowDbKey[devKey] = dbKey;
            }

            row.Uuid = dev.Uuid == Guid.Empty ? "" : dev.Uuid.ToString();
            row.Preset = _store?.GetCurrentPreset(dbKey)?.PresetName ?? "";

            var backed = _svc.GetBackedupDevice(dev);
            if(backed != null && backed.IsCompleted())
            {
                _backupSupport[devKey] = backed.BackupSupported;
                row.Backup = backed.BackupSupported ? "Yes" : "No";
            }
        }

        OnPropertyChanged(nameof(CanBackup));
    }

    // ------------------------------------------------------------------
    // База конфигураций (JSON-пресеты)
    // ------------------------------------------------------------------

    private void OpenDatabase(string fileName)
    {
        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => OpenDatabase(fileName));
            return;
        }

        _store = new JsonDeviceConfigStore(fileName);
        DatabasePath = fileName;
        AppSettings.ActiveConfigDb = fileName;
        AppSettings.Save();
    }

    [RelayCommand]
    private Task DbOpen() => Safe(async () =>
    {
        var file = await Dialogs.OpenFileAsync("Открыть базу конфигураций",
            FileDialogs.Type("Config DB", "*.json"), FileDialogs.All);
        string? path = file == null ? null : FileDialogs.LocalPath(file);
        if(path != null)
            OpenDatabase(path);
    });

    [RelayCommand]
    private Task DbNew() => Safe(async () =>
    {
        var file = await Dialogs.SaveFileAsync("Создать базу конфигураций", "devices.json", "json",
            FileDialogs.Type("Config DB", "*.json"));
        string? path = file == null ? null : FileDialogs.LocalPath(file);
        if(path != null)
            OpenDatabase(path);
    });

    // ------------------------------------------------------------------
    // База данных (MySQL / SQLite)
    // ------------------------------------------------------------------

    /// <summary>Открывает окно со списком всех сохранённых устройств.</summary>
    [RelayCommand]
    private Task BdOpen() => Safe(async () =>
    {
        if(Repo == null)
        {
            await Info("Конфигурация подключения ещё не сохранена. Сохраните настройки и повторите.", "Нет подключения");
            return;
        }

        try
        {
            await Dialogs.ShowLegacyAsync(new DevicesForm(Repo));
        }
        catch(Exception ex)
        {
            await Info($"Не удалось открыть список устройств:\n{ex.Message}", "Ошибка");
        }
    });

    /// <summary>Открывает справочник параметров устройств.</summary>
    [RelayCommand]
    private Task BdDeviceParameters() => Safe(async () =>
    {
        if(Repo == null)
        {
            await Info("Конфигурация подключения ещё не сохранена. Сохраните настройки и повторите.", "Нет подключения");
            return;
        }

        try
        {
            await Dialogs.ShowLegacyAsync(new DeviceParametersForm(Repo));
        }
        catch(Exception ex)
        {
            await Info($"Не удалось открыть параметры устройств:\n{ex.Message}", "Ошибка");
        }
    });

    /// <summary>Удаляет все таблицы схемы AdlpConfig после подтверждения и создаёт их заново.</summary>
    [RelayCommand]
    private Task BdDelete() => Safe(async () =>
    {
        if(Repo == null)
        {
            await Info("Конфигурация подключения ещё не сохранена.", "Нет подключения");
            return;
        }

        bool yes = await Dialogs.ConfirmAsync(
            "Все таблицы приложения будут УДАЛЕНЫ вместе с данными.\n" +
            "После удаления схема будет создана заново (пустая).\n\n" +
            "Продолжить?",
            "Удаление таблиц");
        if(!yes)
            return;

        try
        {
            await Repo.DropSchemaAsync();
            await Repo.EnsureSchemaAsync();

            await Info("Все таблицы удалены и созданы заново.", "Готово");
        }
        catch(Exception ex)
        {
            await Info($"Не удалось удалить таблицы:\n{ex.Message}", "Ошибка");
        }
    });

    // ------------------------------------------------------------------
    // Редакторы
    // ------------------------------------------------------------------

    [RelayCommand]
    private Task OpenEditor() => Safe(async () =>
    {
        if(_store == null)
        {
            await Info("Выберите базу конфигураций (меню «База» → «Открыть базу…» или «Создать базу…»).", Title);
            return;
        }

        var device = GetSelectedDevice();
        if(device == null)
            return;

        var key = DbKey(device);

        if(LiveDeviceTypes.IsExec(device.Name ?? ""))
            await Dialogs.ShowLegacyAsync(new fExecEditor(_svc, device, key, _store, Repo));
        else if(LiveDeviceTypes.IsControl(device.Name ?? ""))
            await Dialogs.ShowLegacyAsync(new fPuEditor(_svc, device, key, _store));
        else
            await Info($"Тип устройства «{device.Name}» не поддерживается конфигуратором.", Title);
    });

    // ------------------------------------------------------------------
    // Конфигурация устройства: файл, БД, запись на устройство
    // ------------------------------------------------------------------

    [RelayCommand]
    private Task SaveConfiguration() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var dlg = new fConfSaver(_svc, device);
        if(!await Dialogs.ShowLegacyAsync(dlg))
            return;

        var configData = dlg.ResultConfig;
        if(configData == null)
            return;

        string jsonString = JsonSerializer.Serialize<DeviceConfigDtoBase>(configData, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

        string deviceName = device.Name ?? "Device";
        var file = await Dialogs.SaveFileAsync("Сохранить конфигурацию",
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
    });

    [RelayCommand]
    private Task SaveConfigurationToDb() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var repo = Repo;
        if(repo == null)
        {
            await Info("Нет подключения к БД конфигураций.", "Ошибка");
            return;
        }

        var dlg = new fConfSaver(_svc, device, repo);

        if(!await Dialogs.ShowLegacyAsync(dlg))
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
            long? existingId = await FindExistingDeviceIdAsync(repo, config);

            if(existingId.HasValue)
            {
                var existingConfig = await repo.LoadAsync(existingId.Value);

                config.Id = existingId.Value;

                // Не затираем имя, ранее заданное в БД.
                if(existingConfig != null && !string.IsNullOrWhiteSpace(existingConfig.Name))
                    config.Name = existingConfig.Name;
            }
            else if((!config.Uuid.HasValue || config.Uuid.Value == Guid.Empty) &&
                    string.IsNullOrWhiteSpace(config.Mac))
            {
                throw new InvalidOperationException("Устройство не передало UUID и MAC-адрес.");
            }

            _svc.SetNet(device, config.Ip, config.Mask, config.Gateway);

            if(!string.IsNullOrWhiteSpace(config.PkListSid))
                _svc.SetSystemId(device, config.PkListSid);

            if(!string.IsNullOrWhiteSpace(config.PkListUuid))
            {
                if(!Guid.TryParse(config.PkListUuid, out Guid uuid))
                    throw new InvalidOperationException($"Некорректный UUID: {config.PkListUuid}");

                _svc.SetUuid(device, uuid.ToString("D"));

                config.Uuid = uuid;
            }

            bool deviceSaved = await WriteConfigurationToDeviceAsync(device, config);

            if(!deviceSaved)
                throw new InvalidOperationException("Устройство не подтвердило запись конфигурации.");

            long savedId = await repo.SaveAsync(config);

            await Info(
                $"Конфигурация успешно записана на устройство и сохранена в БД.\n\nID записи: {savedId}",
                "Сохранение завершено");
        }
        catch(Exception ex)
        {
            await Info($"Ошибка сохранения:\n{ex.GetBaseException().Message}", "Ошибка");
        }
    });

    private static async Task<long?> FindExistingDeviceIdAsync(DeviceConfigRepository repo, DeviceConfigDtoBase config)
    {
        if(!string.IsNullOrWhiteSpace(config.PkListUuid))
        {
            long? id = await repo.FindDeviceIdByListUuidAndBlockAsync(config.PkListUuid, config.Block);

            if(id.HasValue)
                return id;
        }

        if(!string.IsNullOrWhiteSpace(config.Mac))
        {
            string configType = DeviceConfigRepository.ConfigTypeOf(config);

            var matches = (await repo.GetAllHeadersAsync())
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

    [RelayCommand]
    private Task LoadConfiguration() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var file = await Dialogs.OpenFileAsync("Загрузить конфигурацию",
            FileDialogs.Type("JSON файлы", "*.json"), FileDialogs.All);
        if(file == null)
            return;

        string json;
        try
        {
            json = await FileDialogs.ReadAllText(file);
        }
        catch(Exception ex)
        {
            await Info($"Ошибка чтения файла: {ex.Message}", "Ошибка");
            return;
        }

        string? fileType = ConfigFile.ReadConfigType(json);

        DeviceConfigDtoBase? cfg;
        try
        {
            cfg = JsonSerializer.Deserialize<DeviceConfigDtoBase>(json)
                  ?? throw new Exception("Не удалось разобрать конфигурацию.");
        }
        catch(Exception ex)
        {
            string hint = fileType == null
                ? "Файл не содержит поле configType."
                : $"Тип в файле: {fileType}.";
            await Info($"Ошибка парсинга JSON: {ex.Message}\n{hint}", "Ошибка");
            return;
        }

        var dlg = new fConfSaver(_svc, device);

        switch(cfg)
        {
            case PuColorConfigDto pu: dlg.LoadFromConfig(pu); break;
            case ExecConfigDto ex: dlg.LoadFromConfig(ex); break;
            // Можно дописать новые типы
            default:
                await Info($"Тип конфигурации «{cfg.GetType().Name}» не поддерживается.", "Ошибка");
                return;
        }

        if(!await Dialogs.ShowLegacyAsync(dlg))
            return;

        var result = dlg.ResultConfig;
        if(result == null)
            return;

        switch(result)
        {
            case ExecConfigDto exec:
            {
                var execCfg = BuildExecConfig(exec);
                _svc.SetNet(device, exec.Ip, exec.Mask, exec.Gateway);
                bool sent = _svc.WriteExecConfig(device, execCfg, (_, ok) => ReportWriteResult(ok));
                if(!sent)
                    await Info("Не удалось отправить запрос.", Title);
                break;
            }

            case PuColorConfigDto pu:
            {
                var ctrlCfg = BuildPuConfig(pu);
                _svc.SetNet(device, pu.Ip, pu.Mask, pu.Gateway);
                bool sentCtrl = _svc.WriteControlConfig(device, ctrlCfg, (_, ok) => ReportWriteResult(ok));
                if(!sentCtrl)
                    await Info("Не удалось отправить запрос.", Title);
                break;
            }

            default:
                await Info($"Тип «{result.GetType().Name}» не поддерживается.", "Ошибка");
                break;
        }
    });

    /// <summary>Результат записи приходит из сетевого потока — показываем в UI-потоке.</summary>
    private void ReportWriteResult(bool ok) =>
        PostToUi(() => _ = Dialogs.MessageAsync(ok
            ? "Конфигурация записана на устройство"
            : "Не удалось записать конфигурацию (таймаут)."));

    private static LiveExecConfig BuildExecConfig(ExecConfigDto cfg)
    {
        var configuration = new LiveExecConfig
        {
            Block = cfg.Block,
            Channels = cfg.Channels?.ToList() ?? new List<LiveChannelCfg>(),
            Streams = cfg.Streams?.ToList() ?? new List<LiveStreamCfg>()
        };

        if(cfg is Dimmer220ConfigDto dimmer)
        {
            configuration.StartChannel = int.TryParse(dimmer.BaseChannel, out var startChannel)
                ? startChannel
                : 0;
            configuration.DeviceName = dimmer.DeviceName;
            configuration.DeviceBlock = dimmer.DeviceBlock;
            configuration.TargetTemperature = dimmer.TargetTemperature;
            configuration.ArtnetNet2Enabled = dimmer.ArtnetNet2Enabled;
            configuration.ArtnetNet10Enabled = dimmer.ArtnetNet10Enabled;
            configuration.ArtnetNet2Address = dimmer.ArtnetNet2Address;
            configuration.ArtnetNet2Netmask = dimmer.ArtnetNet2Netmask;
            configuration.ArtnetNet10Address = dimmer.ArtnetNet10Address;
            configuration.ArtnetNet10Netmask = dimmer.ArtnetNet10Netmask;
            configuration.StatusTransport = dimmer.StatusTransport;
            configuration.StatusMulticastAddress = dimmer.StatusMulticastAddress;
            configuration.IgmpAddresses = dimmer.IgmpAddresses?.ToList() ?? new List<LiveIgmpAddressCfg>();
        }

        return configuration;
    }

    private static LiveControlConfig BuildPuConfig(PuConfigDtoBase cfg)
    {
        var configuration = new LiveControlConfig
        {
            Block = cfg.Block,
            Priority = cfg.Priority,
            PictureSwitchTime = cfg.PictureSwitchTime,
            PageCount = cfg.PageCount,
            SwapX = cfg.SwapX,
            SwapY = cfg.SwapY,
            Brightness = cfg.Brightness,
            BrightnessSleep = cfg.BrightnessSleep,
            SleepTimeout = cfg.SleepTimeout
        };

        configuration.Channels.AddRange(cfg.Channels);
        configuration.Groups.AddRange(cfg.Groups);
        configuration.Pictures.AddRange(cfg.Pictures);
        configuration.Buttons.AddRange(cfg.Buttons);

        return configuration;
    }

    private Task<bool> WriteConfigurationToDeviceAsync(Device device, DeviceConfigDtoBase config)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        bool sent;

        switch(config)
        {
            case ExecConfigDto exec:
                sent = _svc.WriteExecConfig(device, BuildExecConfig(exec), (_, ok) => tcs.TrySetResult(ok));
                break;

            case PuConfigDtoBase pu:
                sent = _svc.WriteControlConfig(device, BuildPuConfig(pu), (_, ok) => tcs.TrySetResult(ok));
                break;

            default:
                throw new NotSupportedException($"Запись типа {config.GetType().Name} не поддерживается.");
        }

        if(!sent)
            tcs.TrySetResult(false);

        return tcs.Task;
    }

    // ------------------------------------------------------------------
    // Мультикаст и группы
    // ------------------------------------------------------------------

    [RelayCommand]
    private Task Multicast() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        if(Repo == null)
        {
            await Info("Нет подключения к базе данных.");
            return;
        }

        try
        {
            if(device.Uuid == Guid.Empty)
                throw new InvalidOperationException("Устройство не передало UUID.");

            if(!Repo.SupportsListUuid)
                throw new InvalidOperationException("Регистрация через listUUID поддерживается только в MySQL.");

            string pkListUuid = device.Uuid.ToString("D").ToUpperInvariant();

            long deviceId = await Repo.GetOrCreateDeviceIdAsync(
                pkListUuid,
                device.Block,
                device.Name,
                device.Endpoint?.Address.ToString());

            // Окно мультикаста не модальное (как и в WinForms-версии).
            Dialogs.ShowLegacy(new fMulticastEditor(_svc, device, Repo, deviceId));
        }
        catch(Exception ex)
        {
            await Info($"Не удалось открыть настройки мультикаста:\n\n{ex.GetBaseException().Message}", Title);
        }
    });

    [RelayCommand]
    private Task DevicesGroup() => Safe(async () =>
    {
        try
        {
            var connection = AppConfigService.BuildConnectionString(_appConfig);

            _devicesGroupRepository ??= new DevicesGroupRepository(connection, _appConfig.DatabaseType);
            var repo = Repo ??= new DeviceConfigRepository(connection, _appConfig.DatabaseType);

            await _devicesGroupRepository.EnsureSchemaAsync();

            var headers = await _devicesGroupRepository.GetAllHeadersAsync();

            if(headers.Count == 0)
            {
                bool yes = await Dialogs.ConfirmAsync(
                    "Групп устройств ещё нет.\r\n\r\nСоздать первую группу?",
                    "Группы устройств");
                if(!yes)
                    return;

                var nameDialog = new GroupNameDialogViewModel(Dialogs);
                if(!await Dialogs.ShowDialogAsync(nameDialog))
                    return;

                await _devicesGroupRepository.SaveAsync(new DevicesGroupDto { Name = nameDialog.GroupName });
            }

            await Dialogs.ShowDialogAsync(
                new DevicesGroupViewModel(Dialogs, _svc, _devicesGroupRepository, repo));
        }
        catch(Exception ex)
        {
            await Info("Не удалось открыть группы устройств:\r\n" + ex.Message, "Ошибка");
        }
    });

    // ------------------------------------------------------------------
    // Параметры устройства: MAC, сеть, имя, UUID
    // ------------------------------------------------------------------

    /// <summary>Открывает настройки сетевого обнаружения ADL Server.</summary>
    [RelayCommand]
    private Task NetworkSettings() => Safe(async () =>
    {
        await Dialogs.ShowDialogAsync(new NetworkSettingsViewModel(Dialogs));
    });

    [RelayCommand]
    private Task SetMac() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var dlg = new MacDialogViewModel(Dialogs);
        if(await Dialogs.ShowDialogAsync(dlg))
            _svc.SetMac(device, dlg.MacAddress);
    });

    [RelayCommand]
    private Task SetNet() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var dlg = new NetDialogViewModel(Dialogs, currentIp: device.Endpoint?.Address?.ToString() ?? "");
        if(await Dialogs.ShowDialogAsync(dlg))
            _svc.SetNet(device, dlg.IP, dlg.Mask, dlg.Gateway);
    });

    [RelayCommand]
    private Task SetName() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var dlg = new NameDialogViewModel(Dialogs, device.Name ?? "");
        if(await Dialogs.ShowDialogAsync(dlg))
            _svc.SetName(device, dlg.DeviceName);
    });

    [RelayCommand]
    private Task SetUuid() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var dlg = new UuidDialogViewModel(Dialogs, device.Uuid.ToString());
        if(await Dialogs.ShowDialogAsync(dlg))
            _svc.SetUuid(device, dlg.DeviceUuid);
    });

    // ------------------------------------------------------------------
    // Бэкап и прошивка
    // ------------------------------------------------------------------

    [RelayCommand]
    private Task Backup() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        var backed = _svc.GetBackedupDevice(device);
        if(backed == null || !backed.IsCompleted() || !backed.BackupSupported)
        {
            await Info("Устройство не поддерживает бэкап настроек.", Title);
            return;
        }

        await Dialogs.ShowDialogAsync(new BackupViewModel(Dialogs, _svc, device));
    });

    [RelayCommand]
    private Task ResetBackup() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
        {
            await Info("Выберите устройство.", Title);
            return;
        }

        _svc.ResetBackup(device);

        var key = EndpointKey(device);
        _backupSupport.Remove(key);
        _backupProbed.Remove(key);
        OnPropertyChanged(nameof(CanBackup));
    });

    [RelayCommand]
    private Task Firmware() => Safe(async () =>
    {
        var device = GetSelectedDevice();
        if(device == null)
            return;

        await Dialogs.ShowDialogAsync(new FirmwareViewModel(Dialogs, _svc, device));
    });
}
