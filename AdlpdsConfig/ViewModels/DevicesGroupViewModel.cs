using System.Collections.ObjectModel;
using System.Threading;
using System.Text.Encodings.Web;
using System.Text.Json;
using AdlpdsConfig.Controls.Devices;
using AdlpdsConfig.Controls.DevicesGroup;
using AdlpdsConfig.Controls.Devices.NetGate;
using AdlpLib.Core;
using AdlpdsConfig;
using AdlpdsConfig.Infrastructure;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Models.DevicesGroup;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>
/// Управление группами устройств: состав группы, CRUD устройств, импорт/экспорт JSON
/// и глобальная перенумерация блоков/каналов.
/// </summary>
internal sealed partial class DevicesGroupViewModel : ViewModelBase
{
    private readonly AdlpdsService _service;
    private readonly DevicesGroupRepository _groupRepository;
    private readonly DeviceConfigRepository _devicesRepository;
    private bool _suppressGroupSelection;
    private int _deviceLoadVersion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(HasSelectedGroup),
        nameof(CanEditGroup),
        nameof(CanDeleteGroup),
        nameof(CanCreateDevice),
        nameof(CanSaveGroup))]
    private DevicesGroupHeader? _selectedGroup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(HasSelectedDevice),
        nameof(CanEditDevice),
        nameof(CanDeleteDevice))]
    private DeviceRow? _selectedDevice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(IsNotBusy),
        nameof(CanEditGroup),
        nameof(CanDeleteGroup),
        nameof(CanCreateDevice),
        nameof(CanSaveGroup),
        nameof(CanEditDevice),
        nameof(CanDeleteDevice))]
    private bool _isBusy;

    public DevicesGroupViewModel(
        IDialogService dialogs,
        AdlpdsService service,
        DevicesGroupRepository groupRepository,
        DeviceConfigRepository devicesRepository) : base(dialogs)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _groupRepository = groupRepository ?? throw new ArgumentNullException(nameof(groupRepository));
        _devicesRepository = devicesRepository ?? throw new ArgumentNullException(nameof(devicesRepository));
    }

    public override string Title => "Группы устройств";

    public ObservableCollection<DevicesGroupHeader> Groups { get; } = new();

    public ObservableCollection<DeviceRow> Devices { get; } = new();

    public bool IsNotBusy => !IsBusy;
    public bool HasSelectedGroup => SelectedGroup != null;
    public bool HasSelectedDevice => SelectedDevice != null;
    public bool CanEditGroup => HasSelectedGroup && !IsBusy;
    public bool CanDeleteGroup => HasSelectedGroup && !IsBusy;
    public bool CanCreateDevice => HasSelectedGroup && !IsBusy;
    public bool CanSaveGroup => HasSelectedGroup && !IsBusy;
    public bool CanEditDevice => HasSelectedDevice && !IsBusy;
    public bool CanDeleteDevice => HasSelectedDevice && !IsBusy;

    public override async Task OnOpenedAsync()
    {
        await LoadGroupsAsync();
    }

    partial void OnSelectedGroupChanged(DevicesGroupHeader? value)
    {
        if(!_suppressGroupSelection && !IsClosed)
            _ = LoadGroupDevicesAsync(value?.Id);
    }

    private void SetBusy(bool busy) => IsBusy = busy;

    private Task Msg(string text, string caption) =>
        Dialogs.MessageAsync(text, caption);

    private async Task LoadGroupsAsync()
    {
        SetBusy(true);
        try
        {
            var groups = await _groupRepository.GetAllHeadersAsync();
            BindGroups(groups, null);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось загрузить список групп:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }

        await LoadGroupDevicesAsync(SelectedGroup?.Id);
    }

    private async Task ReloadAsync(long? selectId = null)
    {
        SetBusy(true);
        try
        {
            var groups = await _groupRepository.GetAllHeadersAsync();
            BindGroups(groups, selectId);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось загрузить список групп:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }

        await LoadGroupDevicesAsync(SelectedGroup?.Id);
    }

    private void BindGroups(IReadOnlyList<DevicesGroupHeader> groups, long? selectId)
    {
        _suppressGroupSelection = true;
        try
        {
            Groups.Clear();
            foreach(var group in groups)
                Groups.Add(group);

            if(Groups.Count == 0)
            {
                SelectedGroup = null;
            }
            else
            {
                int index = selectId.HasValue
                    ? Math.Max(0, Groups.ToList().FindIndex(g => g.Id == selectId.Value))
                    : 0;

                SelectedGroup = Groups[index];
            }
        }
        finally
        {
            _suppressGroupSelection = false;
        }
    }

    private async Task LoadGroupDevicesAsync(long? groupId)
    {
        int loadVersion = Interlocked.Increment(ref _deviceLoadVersion);
        SetBusy(true);

        try
        {
            if(groupId is null)
            {
                Devices.Clear();
                SelectedDevice = null;
                return;
            }

            var devices = await _groupRepository.GetDevicesAsync(groupId.Value);
            if(loadVersion != Volatile.Read(ref _deviceLoadVersion) || IsClosed)
                return;

            Devices.Clear();
            foreach(var device in devices)
                Devices.Add(new DeviceRow(device));

            SelectedDevice = Devices.Count > 0 ? Devices[0] : null;
        }
        catch(Exception ex)
        {
            if(loadVersion == Volatile.Read(ref _deviceLoadVersion))
                await Msg("Не удалось загрузить устройства группы:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            if(loadVersion == Volatile.Read(ref _deviceLoadVersion))
                SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task CreateGroupAsync()
    {
        if(IsBusy)
            return;

        string? name = await AskGroupNameAsync("");
        if(string.IsNullOrWhiteSpace(name))
            return;

        SetBusy(true);
        try
        {
            long? existing = await _groupRepository.FindGroupIdByNameAsync(name);
            if(existing != null)
            {
                await Msg($"Группа с именем «{name}» уже существует.", "Проверка");
                return;
            }

            long newId = await _groupRepository.SaveAsync(new DevicesGroupDto { Name = name });
            SetBusy(false);
            await ReloadAsync(newId);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось создать группу:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<string?> AskGroupNameAsync(string initial)
    {
        var viewModel = new GroupNameDialogViewModel(Dialogs, initial);
        return await Dialogs.ShowDialogAsync(viewModel) ? viewModel.GroupName : null;
    }

    [RelayCommand]
    private async Task EditGroupAsync()
    {
        var selected = SelectedGroup;
        if(selected == null || IsBusy)
            return;

        string? newName = (await AskGroupNameAsync(selected.Name))?.Trim();
        if(string.IsNullOrWhiteSpace(newName) ||
           string.Equals(newName, selected.Name, StringComparison.Ordinal))
            return;

        SetBusy(true);
        try
        {
            long? existingId = await _groupRepository.FindGroupIdByNameAsync(newName);
            if(existingId != null && existingId.Value != selected.Id)
            {
                await Msg($"Группа с именем «{newName}» уже существует.", "Проверка");
                return;
            }

            var groupDto = await _groupRepository.LoadAsync(selected.Id);
            if(groupDto == null)
            {
                await Msg("Группа не найдена в БД.", "Ошибка");
                return;
            }

            groupDto.Name = newName;
            await _groupRepository.SaveAsync(groupDto);
            SetBusy(false);
            await ReloadAsync(selected.Id);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось переименовать группу:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task DeleteGroupAsync()
    {
        var selected = SelectedGroup;
        if(selected == null || IsBusy)
            return;

        bool yes = await Dialogs.ConfirmAsync(
            $"Удалить группу «{selected.Name}»?\r\nУстройства из неё удалены не будут.",
            "Подтверждение");
        if(!yes)
            return;

        SetBusy(true);
        try
        {
            await _groupRepository.DeleteAsync(selected.Id);
            SetBusy(false);
            await ReloadAsync();
        }
        catch(Exception ex)
        {
            await Msg("Не удалось удалить группу:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Открывает те же редакторы, что и команда «Устройство → Редактор настроек».
    /// Работа выполняется с копией конфигурации из БД; команды чтения/записи физического
    /// устройства в этом режиме отключены.
    /// </summary>
    private async Task<bool> EditDeviceDialogAsync(DeviceConfigDtoBase device)
    {
        switch(device)
        {
            case ExecConfigDto exec:
            {
                var initial = ToLiveExecConfig(exec);
                var editor = new fExecEditor(
                    _service,
                    exec,
                    initial,
                    _devicesRepository,
                    async (editedDevice, config) =>
                    {
                        if(editedDevice is not ExecConfigDto editedExec)
                            throw new InvalidOperationException("Тип редактора не соответствует типу устройства.");

                        ApplyExecConfig(editedExec, config);
                        editedExec.Id = await _devicesRepository.SaveAsync(editedExec);
                    });

                return await Dialogs.ShowLegacyAsync(editor) &&
                       editor.ResultConfig != null &&
                       exec.Id > 0;
            }

            case PuConfigDtoBase pu:
            {
                var initial = ToLiveControlConfig(pu);
                var editor = new fPuEditor(
                    _service,
                    initial,
                    pu is PuColorConfigDto,
                    pu,
                    _devicesRepository,
                    async (editedDevice, config) =>
                    {
                        if(editedDevice is not PuConfigDtoBase editedPu)
                            throw new InvalidOperationException("Тип редактора не соответствует типу устройства.");

                        ApplyControlConfig(editedPu, config);
                        editedPu.Id = await _devicesRepository.SaveAsync(editedPu);
                    });

                return await Dialogs.ShowLegacyAsync(editor) &&
                       editor.ResultConfig != null &&
                       pu.Id > 0;
            }

            case NetGateConfigDto netGate:
            {
                var sidRecords = await _devicesRepository.GetListSidsAsync();
                var editor = new EditNetGateParametersForm(
                    netGate,
                    sidRecords,
                    _devicesRepository,
                    async editedDevice =>
                    {
                        editedDevice.Id = await _devicesRepository.SaveAsync(editedDevice);
                    },
                    blockAssignedByGroup: true);

                return await Dialogs.ShowLegacyAsync(editor) && netGate.Id > 0;
            }

            default:
            {
                var editor = new EditDeviceParametersForm(
                    device,
                    _devicesRepository,
                    async editedDevice =>
                    {
                        editedDevice.Id = await _devicesRepository.SaveAsync(editedDevice);
                    },
                    blockAssignedByGroup: true);

                return await Dialogs.ShowLegacyAsync(editor) && device.Id > 0;
            }
        }
    }

    private static LiveExecConfig ToLiveExecConfig(ExecConfigDto source)
    {
        var config = new LiveExecConfig
        {
            Block = source.Block,
            StartChannel = int.TryParse(source.BaseChannel, out int baseChannel)
                ? baseChannel
                : 0,
            Channels = source.Channels?.Select(CloneExecChannel).ToList() ?? new(),
            Streams = source.Streams?.Select(CloneExecStream).ToList() ?? new()
        };

        if(source is Dimmer220ConfigDto dimmer)
        {
            config.CoreVersion = dimmer.CoreVersion;
            config.DeviceName = dimmer.DeviceName;
            config.ConfigurationState = dimmer.ConfigurationState;
            config.FirmwareRequestFlag = dimmer.FirmwareRequestFlag;
            config.DeviceBlock = dimmer.DeviceBlock;
            config.TargetTemperature = dimmer.TargetTemperature;
            config.ArtnetNet2Enabled = dimmer.ArtnetNet2Enabled;
            config.ArtnetNet10Enabled = dimmer.ArtnetNet10Enabled;
            config.ArtnetNet2Address = dimmer.ArtnetNet2Address;
            config.ArtnetNet2Netmask = dimmer.ArtnetNet2Netmask;
            config.ArtnetNet10Address = dimmer.ArtnetNet10Address;
            config.ArtnetNet10Netmask = dimmer.ArtnetNet10Netmask;
            config.StatusTransport = dimmer.StatusTransport;
            config.StatusMulticastAddress = dimmer.StatusMulticastAddress;
            config.IgmpAddresses = dimmer.IgmpAddresses?.ToList() ?? new();
        }

        return config;
    }

    private static LiveChannelCfg CloneExecChannel(LiveChannelCfg source) => new()
    {
        Local = source.Local,
        GlobalIndex = source.GlobalIndex,
        Name = source.Name,
        Control = source.Control,
        Wide = source.Wide,
        StreamId = source.StreamId,
        Patch = source.Patch,
        Preheat = source.Preheat,
        Limit = source.Limit,
        Curve = source.Curve,
        SwitchDelay = source.SwitchDelay
    };

    private static LiveStreamCfg CloneExecStream(LiveStreamCfg source) => new()
    {
        Index = source.Index,
        Protocol = source.Protocol,
        Universe = source.Universe,
        Address = source.Address
    };

    private static void ApplyExecConfig(ExecConfigDto target, LiveExecConfig config)
    {
        target.Block = config.Block;
        target.BaseChannel = config.StartChannel > 0
            ? config.StartChannel.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : config.GetBaseChannel().ToString(System.Globalization.CultureInfo.InvariantCulture);
        target.Channels = config.Channels.Select(CloneExecChannel).ToList();
        target.Streams = config.Streams.Select(CloneExecStream).ToList();

        if(target is Dimmer220ConfigDto dimmer)
        {
            dimmer.CoreVersion = config.CoreVersion;
            dimmer.DeviceName = config.DeviceName;
            dimmer.ConfigurationState = config.ConfigurationState;
            dimmer.FirmwareRequestFlag = config.FirmwareRequestFlag;
            dimmer.DeviceBlock = config.DeviceBlock;
            dimmer.TargetTemperature = config.TargetTemperature;
            dimmer.ArtnetNet2Enabled = config.ArtnetNet2Enabled;
            dimmer.ArtnetNet10Enabled = config.ArtnetNet10Enabled;
            dimmer.ArtnetNet2Address = config.ArtnetNet2Address;
            dimmer.ArtnetNet2Netmask = config.ArtnetNet2Netmask;
            dimmer.ArtnetNet10Address = config.ArtnetNet10Address;
            dimmer.ArtnetNet10Netmask = config.ArtnetNet10Netmask;
            dimmer.StatusTransport = config.StatusTransport;
            dimmer.StatusMulticastAddress = config.StatusMulticastAddress;
            dimmer.IgmpAddresses = config.IgmpAddresses?.ToList() ?? new();
        }
    }

    private static LiveControlConfig ToLiveControlConfig(PuConfigDtoBase source) => new()
    {
        Block = source.Block,
        Priority = source.Priority,
        PictureSwitchTime = source.PictureSwitchTime,
        PageCount = source.PageCount,
        SwapX = source.SwapX,
        SwapY = source.SwapY,
        Brightness = source.Brightness,
        BrightnessSleep = source.BrightnessSleep,
        SleepTimeout = source.SleepTimeout,
        Channels = source.Channels?.Select(ClonePuChannel).ToList() ?? new(),
        Groups = source.Groups?.Select(ClonePuGroup).ToList() ?? new(),
        Pictures = source.Pictures?.Select(ClonePuPicture).ToList() ?? new(),
        Buttons = source.Buttons?.Select(ClonePuButton).ToList() ?? new()
    };

    private static LiveControlChannelCfg ClonePuChannel(LiveControlChannelCfg source) => new()
    {
        Local = source.Local,
        Name = source.Name,
        Index = source.Index,
        Type = source.Type
    };

    private static LiveControlGroupCfg ClonePuGroup(LiveControlGroupCfg source) => new()
    {
        Local = source.Local,
        Index = source.Index,
        Channels = source.Channels?.ToList() ?? new()
    };

    private static LiveControlPictureCfg ClonePuPicture(LiveControlPictureCfg source) => new()
    {
        Local = source.Local,
        Name = source.Name
    };

    private static LiveControlButtonCfg ClonePuButton(LiveControlButtonCfg source) => new()
    {
        Local = source.Local,
        Page = source.Page,
        LocalChannel = source.LocalChannel,
        PosX = source.PosX,
        PosY = source.PosY,
        Icon = source.Icon,
        Color = source.Color
    };

    private static void ApplyControlConfig(PuConfigDtoBase target, LiveControlConfig config)
    {
        target.Block = config.Block;
        target.Priority = config.Priority;
        target.PictureSwitchTime = config.PictureSwitchTime;
        target.PageCount = config.PageCount;
        target.SwapX = config.SwapX;
        target.SwapY = config.SwapY;
        target.Brightness = config.Brightness;
        target.BrightnessSleep = config.BrightnessSleep;
        target.SleepTimeout = config.SleepTimeout;
        target.Channels = config.Channels.Select(ClonePuChannel).ToList();
        target.Groups = config.Groups.Select(ClonePuGroup).ToList();
        target.Pictures = config.Pictures.Select(ClonePuPicture).ToList();
        target.Buttons = config.Buttons.Select(ClonePuButton).ToList();
    }

    [RelayCommand]
    private async Task CreateDeviceAsync()
    {
        var selectedGroup = SelectedGroup;
        if(selectedGroup == null || IsBusy)
        {
            if(selectedGroup == null)
                await Msg("Сначала выберите группу.", "Ошибка");
            return;
        }

        var createDialog = new CreateDeviceForm();
        if(!await Dialogs.ShowLegacyAsync(createDialog))
            return;

        DeviceConfigDtoBase? newDevice = createDialog.CreatedDevice;
        if(newDevice == null)
        {
            await Msg("Устройство не создано.", "Ошибка");
            return;
        }

        // ПУ и исполнительные устройства используют независимые диапазоны каналов.
        // До открытия редактора показываем следующий канал только своей группы нумерации.
        int nextGlobalChannel = 1;
        foreach(var existingDevice in await _groupRepository.GetDevicesAsync(selectedGroup.Id))
        {
            if((newDevice is PuConfigDtoBase) == (existingDevice is PuConfigDtoBase))
                nextGlobalChannel += GetConfiguredChannelCount(existingDevice);
        }

        AssignGlobalChannelIndices(newDevice, nextGlobalChannel);

        if(!await EditDeviceDialogAsync(newDevice))
            return;

        if(newDevice.Id <= 0)
        {
            await Msg("Устройство не было сохранено в БД.", "Ошибка");
            return;
        }

        SetBusy(true);
        try
        {
            long deviceId = newDevice.Id;

            var groupDto = await _groupRepository.LoadAsync(selectedGroup.Id);
            if(groupDto == null)
            {
                await Msg("Группа не найдена в БД.", "Ошибка");
                return;
            }

            if(!groupDto.DeviceIds.Contains(deviceId))
                groupDto.DeviceIds.Add(deviceId);

            await _groupRepository.SaveAsync(groupDto);
            await ReorderGroupDevicesAsync(selectedGroup.Id, new[] { deviceId });
            SetBusy(false);
            await ReloadAsync(selectedGroup.Id);
            await Msg("Устройство успешно добавлено и прикреплено к группе.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка при сохранении: " + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task DeleteDeviceAsync()
    {
        var selectedGroup = SelectedGroup;
        var device = SelectedDevice;

        if(selectedGroup == null || device == null || IsBusy)
        {
            if(selectedGroup == null || device == null)
                await Msg("Выберите группу и устройство.", "Ошибка");
            return;
        }

        bool yes = await Dialogs.ConfirmAsync(
            $"Удалить устройство «{device.Device.Name} ({device.Device.Mac})» полностью?\r\n" +
            "Оно будет убрано из группы и удалено из БД.",
            "Подтверждение");
        if(!yes)
            return;

        SetBusy(true);
        try
        {
            var groupDto = await _groupRepository.LoadAsync(selectedGroup.Id);
            if(groupDto != null && groupDto.DeviceIds.Remove(device.Device.Id))
                await _groupRepository.SaveAsync(groupDto);

            await _devicesRepository.DeleteAsync(device.Device.Id);
            await ReorderGroupDevicesAsync(selectedGroup.Id);
            SetBusy(false);
            await ReloadAsync(selectedGroup.Id);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось удалить устройство:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task LoadDevicesAsync()
    {
        if(IsBusy)
            return;

        var files = await Dialogs.OpenFilesAsync("Загрузить устройства", FileDialogs.Json);
        if(files.Count == 0)
            return;

        SetBusy(true);
        try
        {
            long targetGroupId;
            var currentGroup = SelectedGroup;

            if(currentGroup != null)
            {
                targetGroupId = currentGroup.Id;
            }
            else
            {
                const string importGroupName = "Импорт";
                long? existing = await _groupRepository.FindGroupIdByNameAsync(importGroupName);
                targetGroupId = existing ?? await _groupRepository.SaveAsync(
                    new DevicesGroupDto { Name = importGroupName });
            }

            var groupDto = await _groupRepository.LoadAsync(targetGroupId)
                           ?? new DevicesGroupDto { Id = targetGroupId };
            groupDto.DeviceIds ??= new List<long>();

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            int imported = 0;
            int failed = 0;
            int cancelled = 0;
            var appendedDeviceIds = new List<long>();

            foreach(var file in files)
            {
                try
                {
                    string json = await FileDialogs.ReadAllText(file);
                    var device = JsonSerializer.Deserialize<DeviceConfigDtoBase>(json, options);
                    if(device == null)
                    {
                        failed++;
                        continue;
                    }

                    NormalizeDevice(device, Path.GetFileNameWithoutExtension(file.Name));
                    // Импорт всегда создаёт/обновляет запись по выбранной паре SID/UUID,
                    // а не по идентификатору БД из исходного JSON.
                    device.Id = 0;

                    // Для импорта используем тот же типовой редактор, что и для
                    // команды «Изменить» в группе и основного окна конфигуратора.
                    if(!await EditDeviceDialogAsync(device))
                    {
                        cancelled++;
                        continue;
                    }

                    DeviceConfigDtoBase editedDevice = device;
                    long deviceId = editedDevice.Id;
                    if(deviceId <= 0)
                        throw new InvalidOperationException("Устройство не было сохранено в БД после назначения SID/UUID.");

                    if(!groupDto.DeviceIds.Contains(deviceId))
                        groupDto.DeviceIds.Add(deviceId);

                    appendedDeviceIds.Add(deviceId);
                    imported++;
                }
                catch(Exception ex)
                {
                    failed++;
                    System.Diagnostics.Debug.WriteLine(
                        $"Ошибка импорта файла {file.Name}: {ex.GetBaseException().Message}");
                }
            }

            await _groupRepository.SaveAsync(groupDto);
            await ReorderGroupDevicesAsync(targetGroupId, appendedDeviceIds);
            SetBusy(false);
            await ReloadAsync(targetGroupId);

            string message = $"Загружено устройств: {imported}.";
            if(cancelled > 0) message += $"\nОтменено пользователем: {cancelled}.";
            if(failed > 0) message += $"\nНе удалось загрузить: {failed}.";
            await Msg(message, "Загрузка завершена");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка загрузки: " + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static void NormalizeDevice(DeviceConfigDtoBase device, string fileName)
    {
        if(string.IsNullOrWhiteSpace(device.Name))
        {
            device.Name = !string.IsNullOrWhiteSpace(fileName)
                ? fileName
                : (!string.IsNullOrWhiteSpace(device.Mac) ? device.Mac : "Device");
        }
    }

    /// <summary>
    /// Перенумеровывает устройства только внутри группы в порядке блоков.
    /// Каждое устройство получает отдельный последовательный блок.
    /// Исполнительные устройства и ПУ имеют независимые диапазоны каналов,
    /// каждый из которых начинается с 1.
    /// </summary>
    private async Task ReorderGroupDevicesAsync(
        long groupId,
        IReadOnlyCollection<long>? appendDeviceIds = null)
    {
        var devices = await _groupRepository.GetDevicesAsync(groupId);

        // Новые элементы должны идти после ранее добавленных, независимо от временного
        // Block, который мог выставить редактор при сохранении конфигурации.
        if(appendDeviceIds is { Count: > 0 })
        {
            var devicesById = devices.ToDictionary(device => device.Id);
            var appendIds = appendDeviceIds.Distinct().ToList();
            var appendSet = appendIds.ToHashSet();
            var appendedDevices = appendIds
                .Where(devicesById.ContainsKey)
                .Select(id => devicesById[id])
                .ToList();

            devices.RemoveAll(device => appendSet.Contains(device.Id));
            devices.AddRange(appendedDevices);
        }

        int block = 1;
        int nextExecutiveChannel = 1;
        int nextPuChannel = 1;

        foreach(var device in devices)
        {
            device.Block = block++;

            if(device is PuConfigDtoBase)
                nextPuChannel = AssignGlobalChannelIndices(device, nextPuChannel);
            else
                nextExecutiveChannel = AssignGlobalChannelIndices(device, nextExecutiveChannel);

            await _devicesRepository.SaveAsync(device);
        }
    }

    /// <summary>Количество каналов, реально сохранённых в конфигурации устройства.</summary>
    private static int GetConfiguredChannelCount(DeviceConfigDtoBase device) =>
        device switch
        {
            ExecConfigDto exec => exec.Channels?.Count ?? 0,
            PuConfigDtoBase pu => pu.Channels?.Count ?? 0,
            NetGateConfigDto gate => gate.Channels?.Count ?? 0,
            _ => 0
        };

    /// <summary>
    /// Назначает каналам устройства последовательные глобальные индексы.
    /// Local используется только для порядка каналов внутри устройства, но не как смещение.
    /// Возвращает первый свободный глобальный индекс для следующего устройства.
    /// </summary>
    private static int AssignGlobalChannelIndices(
        DeviceConfigDtoBase device,
        int firstGlobalChannel)
    {
        int nextGlobalChannel = firstGlobalChannel;

        switch(device)
        {
            case ExecConfigDto exec:
                exec.BaseChannel = firstGlobalChannel.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);

                foreach(var channel in exec.Channels?.OrderBy(x => x.Local)
                             ?? Enumerable.Empty<LiveChannelCfg>())
                {
                    channel.GlobalIndex = nextGlobalChannel;
                    channel.Name = $"Канал {nextGlobalChannel}";
                    nextGlobalChannel++;
                }
                break;

            case PuConfigDtoBase pu:
                foreach(var channel in pu.Channels?.OrderBy(x => x.Local)
                             ?? Enumerable.Empty<LiveControlChannelCfg>())
                {
                    channel.Index = nextGlobalChannel;
                    channel.Name = $"Канал {nextGlobalChannel}";
                    nextGlobalChannel++;
                }
                break;

            case NetGateConfigDto gate:
                foreach(var channel in gate.Channels?.OrderBy(x => x.Local)
                             ?? Enumerable.Empty<NetGateChannelCfg>())
                {
                    channel.Index = nextGlobalChannel;
                    channel.Name = $"Линия {nextGlobalChannel}";
                    nextGlobalChannel++;
                }
                break;
        }

        return nextGlobalChannel;
    }

    [RelayCommand]
    private async Task EditDeviceAsync()
    {
        var selectedGroup = SelectedGroup;
        var selectedDevice = SelectedDevice;

        if(selectedGroup == null || selectedDevice == null || IsBusy)
            return;

        SetBusy(true);
        try
        {
            var device = await _devicesRepository.LoadAsync(selectedDevice.Device.Id);
            if(device == null)
            {
                await Msg("Устройство не найдено в БД.", "Ошибка");
                return;
            }

            if(!await EditDeviceDialogAsync(device))
                return;

            await ReorderGroupDevicesAsync(selectedGroup.Id);
            SetBusy(false);
            await ReloadAsync(selectedGroup.Id);
            await Msg("Изменения сохранены.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка при редактировании: " + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if(IsBusy)
            return;

        long? selectedGroupId = SelectedGroup?.Id;
        SetBusy(true);
        try
        {
            if(!selectedGroupId.HasValue)
            {
                await Msg("Сначала выберите группу для пересчёта каналов.", "Проверка");
                return;
            }

            await ReorderGroupDevicesAsync(selectedGroupId.Value);
            SetBusy(false);
            await ReloadAsync(selectedGroupId);
            await Msg(
                "Пересчёт завершён: каждому устройству группы назначен отдельный блок. " +
                "Нумерация исполнительных устройств и ПУ ведётся отдельно, в каждом диапазоне с 1.",
                "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка при обновлении: " + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task LoadGroupAsync()
    {
        if(IsBusy)
            return;

        var file = await Dialogs.OpenFileAsync("Загрузить группу", FileDialogs.Json);
        if(file == null)
            return;

        SetBusy(true);
        try
        {
            string json = await FileDialogs.ReadAllText(file);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var package = JsonSerializer.Deserialize<DevicesGroupPackage>(json, options);

            if(package == null || string.IsNullOrWhiteSpace(package.GroupName) || package.Devices == null)
            {
                await Msg("Некорректный файл JSON.", "Ошибка");
                return;
            }

            long? existingGroupId = await _groupRepository.FindGroupIdByNameAsync(package.GroupName);
            long groupId;
            DevicesGroupDto? groupDto = null;

            if(existingGroupId != null)
            {
                bool yes = await Dialogs.ConfirmAsync(
                    $"Группа «{package.GroupName}» уже существует. Перезаписать?", "Вопрос");
                if(!yes)
                    return;

                groupId = existingGroupId.Value;
                groupDto = await _groupRepository.LoadAsync(groupId)
                           ?? throw new InvalidOperationException("Существующая группа не найдена.");
                // Изменение списка пока только в памяти. Старый состав останется в БД,
                // если пользователь отменит импорт или исправление SID/UUID завершится ошибкой.
                groupDto.DeviceIds.Clear();
            }
            else
            {
                groupId = await _groupRepository.SaveAsync(
                    new DevicesGroupDto { Name = package.GroupName });
                groupDto = new DevicesGroupDto { Id = groupId, Name = package.GroupName };
            }

            groupDto.DeviceIds ??= new List<long>();

            int imported = 0;
            int cancelled = 0;
            foreach(var device in package.Devices)
            {
                device.Id = 0;
                if(!await EditDeviceDialogAsync(device))
                {
                    cancelled++;
                    continue;
                }

                long deviceId = device.Id;
                if(deviceId <= 0)
                    throw new InvalidOperationException(
                        $"Устройство «{device.Name}» не было сохранено после назначения SID/UUID.");

                if(!groupDto.DeviceIds.Contains(deviceId))
                    groupDto.DeviceIds.Add(deviceId);

                imported++;
            }

            await _groupRepository.SaveAsync(groupDto);
            await ReorderGroupDevicesAsync(groupId, groupDto.DeviceIds);
            SetBusy(false);
            await ReloadAsync(groupId);
            string loadMessage = $"Группа успешно загружена. Добавлено устройств: {imported}.";
            if(cancelled > 0)
                loadMessage += $" Отменено: {cancelled}.";
            await Msg(loadMessage, "Загрузка завершена");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка загрузки: " + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task SaveGroupAsync()
    {
        var selectedGroup = SelectedGroup;
        if(selectedGroup == null || IsBusy)
        {
            if(selectedGroup == null)
                await Msg("Выберите группу для сохранения.", "Ошибка");
            return;
        }

        var file = await Dialogs.SaveFileAsync(
            "Сохранить группу",
            $"{selectedGroup.Name}.json",
            "json",
            FileDialogs.Json);
        if(file == null)
            return;

        SetBusy(true);
        try
        {
            var devices = await _groupRepository.GetDevicesAsync(selectedGroup.Id);
            var package = new DevicesGroupPackage
            {
                GroupName = selectedGroup.Name,
                Devices = devices
            };

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            await FileDialogs.WriteAllText(file, JsonSerializer.Serialize(package, options));
            await Msg("Группа успешно сохранена в JSON.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка сохранения: " + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

}

internal sealed class DevicesGroupPackage
{
    public DevicesGroupPackage() { }

    public string GroupName { get; set; } = "";
    public List<DeviceConfigDtoBase> Devices { get; set; } = new();
}