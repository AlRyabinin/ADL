using Avalonia.Threading;
using AdlpdsConfig.Controls;
using AdlpdsConfig.Controls.DevicesGroup;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.Core;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Models.DevicesGroup;
using System.Text.Json;

namespace AdlpdsConfig;

// Часть окна fMain: загрузка конфигурации на устройство, группы, установка параметров, бэкап, прошивка.
public sealed partial class fMain
{
    private async Task LoadConfigurationAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        var file = await FileDialogs.OpenFile(this, "Загрузить конфигурацию",
            FileDialogs.Type("JSON файлы", "*.json"), FileDialogs.All);
        if(file == null) return;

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

        var dlg = new fConfSaver(Svc, device);

        switch(cfg)
        {
            case PuColorConfigDto pu: dlg.LoadFromConfig(pu); break;
            case ExecConfigDto ex: dlg.LoadFromConfig(ex); break;
            //Можно дописать новые
            default:
                await Info($"Тип конфигурации «{cfg.GetType().Name}» не поддерживается.", "Ошибка");
                return;
        }

        if(!await dlg.ShowDialog<bool>(this))
            return;

        var result = dlg.ResultConfig;
        if(result == null) return;

        switch(result)
        {
            case ExecConfigDto exec:
            {
                var execCfg = BuildExecConfig(exec);
                Svc.SetNet(device, exec.Ip, exec.Mask, exec.Gateway);
                bool sent = Svc.WriteExecConfig(device, execCfg, (dev, ok) => ReportWriteResult(ok));
                if(!sent)
                    await Info("Не удалось отправить запрос.", Title ?? "");
                break;
            }

            case PuColorConfigDto pu:
            {
                var ctrlCfg = BuildPUConfig(pu);
                Svc.SetNet(device, pu.Ip, pu.Mask, pu.Gateway);
                bool sentCtrl = Svc.WriteControlConfig(device, ctrlCfg, (dev, ok) => ReportWriteResult(ok));
                if(!sentCtrl)
                    await Info("Не удалось отправить запрос.", Title ?? "");
                break;
            }

            default:
                await Info($"Тип «{result.GetType().Name}» не поддерживается.", "Ошибка");
                break;
        }
    }

    /// <summary>Результат записи приходит из сетевого потока — показываем в UI-потоке.</summary>
    private void ReportWriteResult(bool ok) =>
        Dispatcher.UIThread.Post(() =>
        {
            if(_closed) return;
            _ = Dialogs.Message(this, ok
                ? "Конфигурация записана на устройство"
                : "Не удалось записать конфигурацию (таймаут).");
        });

    private LiveExecConfig BuildExecConfig(ExecConfigDto cfg)
    {
        var configuration = new LiveExecConfig { Block = cfg.Block };
        configuration.Channels.AddRange(cfg.Channels);
        configuration.Streams.AddRange(cfg.Streams);
        return configuration;
    }

    private LiveControlConfig BuildPUConfig(PuConfigDtoBase cfg)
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
                sent = Svc.WriteExecConfig(device, BuildExecConfig(exec), (dev, ok) => tcs.TrySetResult(ok));
                break;

            case PuConfigDtoBase pu:
                sent = Svc.WriteControlConfig(device, BuildPUConfig(pu), (dev, ok) => tcs.TrySetResult(ok));
                break;

            default:
                throw new NotSupportedException($"Запись типа {config.GetType().Name} не поддерживается.");
        }

        if(!sent)
            tcs.TrySetResult(false);

        return tcs.Task;
    }

    private async Task DevicesGroupAsync()
    {
        try
        {
            _devicesGroupRepository ??= new DevicesGroupRepository(
                AppConfigService.BuildConnectionString(_appConfig),
                _appConfig.DatabaseType);

            _repo ??= new DeviceConfigRepository(
                AppConfigService.BuildConnectionString(_appConfig),
                _appConfig.DatabaseType);

            await _devicesGroupRepository.EnsureSchemaAsync();

            var headers = await _devicesGroupRepository.GetAllHeadersAsync();

            if(headers.Count == 0)
            {
                bool yes = await Dialogs.Confirm(this,
                    "Групп устройств ещё нет.\r\n\r\nСоздать первую группу?",
                    "Группы устройств");
                if(!yes)
                    return;

                string? name = await AskGroupNameAsync("");
                if(string.IsNullOrWhiteSpace(name))
                    return;

                await _devicesGroupRepository.SaveAsync(new DevicesGroupDto { Name = name });
            }

            var frm = new miDevicesGroup(_devicesGroupRepository, _repo);
            await frm.ShowDialog(this);
        }
        catch(Exception ex)
        {
            await Info("Не удалось открыть группы устройств:\r\n" + ex.Message, "Ошибка");
        }
    }

    /// <summary>Спрашивает имя группы. Возвращает null, если отменили.</summary>
    private async Task<string?> AskGroupNameAsync(string initial)
    {
        var dlg = new GroupNameDialog(initial);
        return await dlg.ShowDialog<bool>(this) ? dlg.GroupName : null;
    }

    private async Task SetMacAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        var dlg = new fMacDialog();
        if(await dlg.ShowDialog<bool>(this))
            Svc.SetMac(device, dlg.MacAddress);
    }

    private async Task SetNetAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        var dlg = new fNetDialog(currentIP: device.Endpoint?.Address?.ToString() ?? "");
        if(await dlg.ShowDialog<bool>(this))
            Svc.SetNet(device, dlg.IP, dlg.Mask, dlg.Gateway);
    }

    private async Task SetNameAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        var dlg = new fNameDialog(device.Name ?? "");
        if(await dlg.ShowDialog<bool>(this))
            Svc.SetName(device, dlg.DeviceName);
    }

    private async Task SetUuidAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        var dlg = new fUuidDialog(device.Uuid.ToString());
        if(await dlg.ShowDialog<bool>(this))
            Svc.SetUuid(device, dlg.DeviceUuid);
    }

    private async Task BackupAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        var backed = Svc.GetBackedupDevice(device);
        if(backed == null || !backed.IsCompleted() || !backed.BackupSupported)
        {
            await Info("Устройство не поддерживает бэкап настроек.", Title ?? "");
            return;
        }

        await new fBackup(Svc, device).ShowDialog(this);
    }

    private async Task ResetBackupAsync()
    {
        var device = GetSelectedDevice();
        if(device == null)
        {
            await Info("Выберите устройство.", Title ?? "");
            return;
        }

        Svc.ResetBackup(device);

        var key = EndpointKey(device);
        mBackupSupport.Remove(key);
        mBackupProbed.Remove(key);
    }

    private async Task FirmwareAsync()
    {
        var device = GetSelectedDevice();
        if(device == null) return;

        await new fFirmware(Svc, device).ShowDialog(this);
    }
}
