using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AdlpdsConfig.Controls;
using AdlpdsConfig.Controls.Database;
using AdlpdsConfig.Utils;
using AdlpdsConfig.Pages.Main;
using AdlpLib.Configuration.Application;
using AdlpLib.Core;
using AdlpLib.LiveConfig;

namespace AdlpdsConfig;

// Часть окна fMain: события, таймер списка устройств, базы конфигураций и подключение к БД.
public sealed partial class fMain
{
    private void WireEvents()
    {
        miDbOpen.Click += (_, _) => Safe(DbOpenAsync);
        miDbNew.Click += (_, _) => Safe(DbNewAsync);
        bdOpen.Click += (_, _) => Safe(BdOpenAsync);
        bdDelete.Click += (_, _) => Safe(BdDeleteAsync);

        miEditor.Click += (_, _) => Safe(OpenEditorForSelectedAsync);
        miSaveConfiguration.Click += (_, _) => Safe(SaveConfigurationAsync);
        miSaveConfigurationToDb.Click += (_, _) => Safe(SaveConfigurationToDbAsync);
        miLoadConfiguration.Click += (_, _) => Safe(LoadConfigurationAsync);
        miMulticastConfiguration.Click += (_, _) => Safe(MulticastAsync);
        miDevicesGroup.Click += (_, _) => Safe(DevicesGroupAsync);
        miSetMac.Click += (_, _) => Safe(SetMacAsync);
        miSetNet.Click += (_, _) => Safe(SetNetAsync);
        miSetName.Click += (_, _) => Safe(SetNameAsync);
        miSetUuid.Click += (_, _) => Safe(SetUuidAsync);
        miFirmware.Click += (_, _) => Safe(FirmwareAsync);
        miBackup.Click += (_, _) => Safe(BackupAsync);
        miResetBackup.Click += (_, _) => Safe(ResetBackupAsync);

        lDevices.SelectionChanged += (_, _) => DevicesSelectionChanged();
        lDevices.DoubleTapped += (_, e) =>
        {
            if(e.Source is Avalonia.Visual v && v.GetSelfAndVisualAncestors().OfType<DataGridRow>().Any())
                Safe(OpenEditorForSelectedAsync);
        };

        tTimer.Tick += (_, _) => TimerTick();
    }

    private async Task OnOpenedAsync()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            AppSettings.Load();

            await InitServiceAsync();
            await InitRepositoryAsync();

            var defPath = Path.Combine(AppContext.BaseDirectory, "configdb", "devices.json");
            if(Store == null && File.Exists(AppSettings.ActiveConfigDb))
                OpenDatabase(AppSettings.ActiveConfigDb);
            else if(Store == null && File.Exists(defPath))
                OpenDatabase(defPath);
        }
        catch(Exception ex)
        {
            await Info(ex.GetBaseException().Message, "Ошибка запуска");
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        _closed = true;
        StopService();
        Store?.Dispose();
        base.OnClosing(e);
    }

    private void OpenDatabase(string fileName)
    {
        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => OpenDatabase(fileName));
            return;
        }

        Store = new JsonDeviceConfigStore(fileName);
        ViewModel.DatabasePath = fileName;
        AppSettings.ActiveConfigDb = fileName;
        AppSettings.Save();
    }

    private async Task DbOpenAsync()
    {
        var file = await FileDialogs.OpenFile(this, "Открыть базу конфигураций",
            FileDialogs.Type("Config DB", "*.json"), FileDialogs.All);
        string? path = file == null ? null : FileDialogs.LocalPath(file);
        if(path != null)
            OpenDatabase(path);
    }

    private async Task DbNewAsync()
    {
        var file = await FileDialogs.SaveFile(this, "Создать базу конфигураций", "devices.json", "json",
            FileDialogs.Type("Config DB", "*.json"));
        string? path = file == null ? null : FileDialogs.LocalPath(file);
        if(path != null)
            OpenDatabase(path);
    }

    private async Task OpenEditorForSelectedAsync()
    {
        if(Store == null)
        {
            await Info("Выберите базу конфигураций (меню «База» → «Открыть базу…» или «Создать базу…»).", Title ?? "");
            return;
        }

        var device = GetSelectedDevice();
        if(device == null)
            return;

        var key = DbKey(device);

        if(LiveDeviceTypes.IsExec(device.Name ?? ""))
        {
            await new fExecEditor(Svc, device, key, Store).ShowDialog(this);
        }
        else if(LiveDeviceTypes.IsControl(device.Name ?? ""))
        {
            await new fPuEditor(Svc, device, key, Store).ShowDialog(this);
        }
        //else if (LiveDeviceTypes.IsGate(device.Name ?? ""))
        //{
        //    await new fGateEditor(Svc, device, key, Store).ShowDialog(this);
        //}
        else
        {
            await Info($"Тип устройства «{device.Name}» не поддерживается конфигуратором.", Title ?? "");
        }
    }

    private void TimerTick()
    {
        if(Svc == null || _closed)
            return;

        var devices = Svc.GetDevices();
        ViewModel.DeviceCountText = $"Devices: {devices.Length}";

        var newKeys = new Dictionary<string, Device>();
        foreach(var d in devices)
        {
            var key = EndpointKey(d);
            newKeys[key] = d;

            // Авто-проба поддержки бэкапа: только один раз на устройство.
            // Дальнейшие попытки — только по явному действию пользователя (Сброс счётчика бэкапа).
            if(!mBackupProbed.Contains(key) &&
               !mBackupSupport.ContainsKey(key) &&
               Svc.GetBackedupDevice(d) == null)
            {
                Svc.ProbeBackup(d);
                mBackupProbed.Add(key);
            }
        }

        // Удаляем исчезнувшие устройства; уже известные убираем из newKeys.
        for(int i = ViewModel.Devices.Count - 1; i >= 0; i--)
        {
            var key = ViewModel.Devices[i].Key;
            if(!newKeys.ContainsKey(key))
            {
                mBackupSupport.Remove(key);
                mBackupProbed.Remove(key);
                mRowDbKey.Remove(key);
                ViewModel.Devices.RemoveAt(i);
            }
            else
                newKeys.Remove(key);
        }

        // Новые устройства
        foreach(var d in newKeys.Values)
        {
            string preset = Store?.GetCurrentPreset(DbKey(d))?.PresetName ?? "";
            var row = new DeviceListRow
            {
                Key = EndpointKey(d),
                Type = d.Name ?? "",
                Block = d.Block,
                Ip = d.Endpoint?.Address?.ToString() ?? "",
                Uuid = d.Uuid.ToString(),
                Preset = preset,
                Backup = "…"
            };
            mRowDbKey[row.Key] = DbKey(d);
            ViewModel.Devices.Add(row);
        }

        // Обновляем пресет и статус поддержки бэкапа
        foreach(var row in ViewModel.Devices)
        {
            var devKey = row.Key;
            var dev = devices.FirstOrDefault(ds => EndpointKey(ds) == devKey);
            if(dev == null)
                continue;

            // Обновляем данные строки по текущему состоянию устройства.
            row.Type = dev.Name ?? "";
            row.Block = dev.Block;
            row.Ip = dev.Endpoint?.Address?.ToString() ?? "";

            // При смене UUID устройства переносим его пресеты на новый идентификатор
            var dbKey = DbKey(dev);
            if(mRowDbKey.TryGetValue(devKey, out var rowDbKey) && rowDbKey != dbKey)
            {
                Store?.MoveDevicePresets(rowDbKey, dbKey);
                mRowDbKey[devKey] = dbKey;
            }

            // Колонка UUID — в соответствии с текущим состоянием устройства
            row.Uuid = dev.Uuid == Guid.Empty ? "" : dev.Uuid.ToString();

            row.Preset = Store?.GetCurrentPreset(dbKey)?.PresetName ?? "";

            var backed = Svc.GetBackedupDevice(dev);
            if(backed != null && backed.IsCompleted())
            {
                mBackupSupport[devKey] = backed.BackupSupported;
                row.Backup = backed.BackupSupported ? "Yes" : "No";
            }
        }
        UpdateBackupButton();
    }

    /// <summary>
    /// Пытается создать репозиторий по сохранённой конфигурации подключения
    /// и убедиться, что схема БД создана. Если конфиг ещё не сохранён —
    /// оставляет <c>_repo = null</c>, кнопки БД будут показывать «нет подключения».
    /// </summary>
    private async Task InitRepositoryAsync()
    {
        try
        {
            if(!File.Exists(AppConfigService.ConfigFilePath))
            {
                _repo = null;
                return;
            }

            var cfg = AppConfigService.Load();
            var cs = AppConfigService.BuildConnectionString(cfg);

            var repo = new DeviceConfigRepository(cs, cfg.DatabaseType);
            await repo.EnsureSchemaAsync();

            _repo = repo;

            UpdateDatabaseSaveButton();
        }
        catch(Exception exc)
        {
            _repo = null;

            System.Diagnostics.Debug.WriteLine($"[InitRepository] {exc}");

            ShowDatabaseError(exc.Message);
        }
    }

    private void ShowDatabaseError(string message)
    {
        if(_closed)
            return;

        if(!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShowDatabaseError(message));
            return;
        }

        _ = Dialogs.Message(this, message, "Ошибка подключения к БД");
    }

    /// <summary>Открывает окно со списком всех сохранённых устройств.</summary>
    private async Task BdOpenAsync()
    {
        if(_repo == null)
        {
            await Info("Конфигурация подключения ещё не сохранена. Сохраните настройки и повторите.", "Нет подключения");
            return;
        }

        try
        {
            await new DevicesForm(_repo).ShowDialog(this);
        }
        catch(Exception ex)
        {
            await Info($"Не удалось открыть список устройств:\n{ex.Message}", "Ошибка");
        }
    }

    /// <summary>Удаляет все таблицы схемы AdlpConfig после подтверждения и создаёт их заново.</summary>
    private async Task BdDeleteAsync()
    {
        if(_repo == null)
        {
            await Info("Конфигурация подключения ещё не сохранена.", "Нет подключения");
            return;
        }

        bool yes = await Dialogs.Confirm(this,
            "Все таблицы приложения будут УДАЛЕНЫ вместе с данными.\n" +
            "После удаления схема будет создана заново (пустая).\n\n" +
            "Продолжить?",
            "Удаление таблиц");
        if(!yes) return;

        try
        {
            await _repo.DropSchemaAsync();
            await _repo.EnsureSchemaAsync();

            await Info("Все таблицы удалены и созданы заново.", "Готово");
        }
        catch(Exception ex)
        {
            await Info($"Не удалось удалить таблицы:\n{ex.Message}", "Ошибка");
        }
    }

    private async Task MulticastAsync()
    {
        var device = GetSelectedDevice();

        if(device == null)
            return;

        if(_repo == null)
        {
            await Info("Нет подключения к базе данных.");
            return;
        }

        try
        {
            if(device.Uuid == Guid.Empty)
                throw new InvalidOperationException("Устройство не передало UUID.");

            if(!_repo.SupportsListUuid)
                throw new InvalidOperationException("Регистрация через listUUID поддерживается только в MySQL.");

            string pkListUuid = device.Uuid.ToString("D").ToUpperInvariant();

            long deviceId = await _repo.GetOrCreateDeviceIdAsync(
                pkListUuid,
                device.Block,
                device.Name,
                device.Endpoint?.Address.ToString());

            // Окно мультикаста не модальное (как и в WinForms-версии).
            new fMulticastEditor(Svc, device, _repo, deviceId).Show(this);
        }
        catch(Exception ex)
        {
            await Info($"Не удалось открыть настройки мультикаста:\n\n{ex.GetBaseException().Message}", Title ?? "");
        }
    }
}
