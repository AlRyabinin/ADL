using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using AdlpdsConfig.Controls.Devices;
using AdlpdsConfig.Controls.Devices.NetGate;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.NetGate;
using AdlpLib.Models.Devices.PU;
using AdlpLib.Models.DevicesGroup;

namespace AdlpdsConfig.Controls.DevicesGroup;

public sealed partial class miDevicesGroup : Window
{
    /// <summary>
    /// Порядок типов устройств для сортировки при расстановке Block.
    /// Всё, чего нет в словаре, уедет в конец списка.
    /// </summary>
    private static readonly Dictionary<string, int> DeviceTypeOrder =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["IKB"] = 1,
            ["DIM220"] = 2,
            ["Dimmer cabinet"] = 3,
            ["NetGate"] = 4,
        };

    private readonly DevicesGroupRepository? _groupRepository;
    private readonly DeviceConfigRepository? _devicesRepository;

    private bool _loading;

    // Конструктор без параметров нужен XAML-предпросмотру Avalonia.
    public miDevicesGroup()
    {
        InitializeComponent();
    }

    public miDevicesGroup(DevicesGroupRepository groupRepo, DeviceConfigRepository deviceRepo) : this()
    {
        _groupRepository = groupRepo ?? throw new ArgumentNullException(nameof(groupRepo));
        _devicesRepository = deviceRepo ?? throw new ArgumentNullException(nameof(deviceRepo));

        GroupsComboBox.SelectionChanged += async (_, _) => await GroupsSelectionChangedAsync();
        CreateButton.Click += async (_, _) => await CreateGroupAsync();
        DeleteButton.Click += async (_, _) => await DeleteGroupAsync();
        CreateDeviceButton.Click += async (_, _) => await CreateDeviceAsync();
        DeleteDeviceButton.Click += async (_, _) => await DeleteDeviceAsync();
        LoadDeviceButton.Click += async (_, _) => await LoadDevicesFromFilesAsync();
        EditButton.Click += async (_, _) => await EditDeviceAsync();
        RefreshButton.Click += async (_, _) => await RefreshAsync();
        LoadGroupButton.Click += async (_, _) => await LoadGroupFromFileAsync();
        SaveGroupButton.Click += async (_, _) => await SaveGroupToFileAsync();
        EditGroupButton.Click += async (_, _) => await EditGroupAsync();

        Opened += async (_, _) => await LoadGroupsAsync();
    }

    private Task Msg(string text, string caption) => Dialogs.Message(this, text, caption);

    private void SetBusy(bool busy)
    {
        // Аналог UseWaitCursor + Enabled = false из WinForms.
        IsEnabled = !busy;
        Cursor = busy ? new Cursor(StandardCursorType.Wait) : null;
    }

    private async Task LoadGroupsAsync()
    {
        try
        {
            SetBusy(true);
            var groups = await _groupRepository!.GetAllHeadersAsync();
            BindGroups(groups, null);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось загрузить список групп:\r\n" + ex.Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }

        await LoadGroupDevicesAsync(SelectedGroup?.Id);
        UpdateButtonsState();
    }

    private async Task ReloadAsync(long? selectId = null)
    {
        try
        {
            SetBusy(true);
            var groups = await _groupRepository!.GetAllHeadersAsync();
            BindGroups(groups, selectId);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось загрузить список групп:\r\n" + ex.Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
            UpdateButtonsState();
        }

        await LoadGroupDevicesAsync(SelectedGroup?.Id);
    }

    private void BindGroups(List<DevicesGroupHeader> groups, long? selectId)
    {
        // Загрузку устройств выбранной группы выполняет вызывающий код, поэтому событие выбора подавляем.
        _loading = true;
        try
        {
            GroupsComboBox.ItemsSource = groups;

            if(groups.Count == 0)
            {
                GroupsComboBox.SelectedIndex = -1;
            }
            else
            {
                int idx = selectId is null
                    ? 0
                    : Math.Max(0, groups.FindIndex(g => g.Id == selectId.Value));
                GroupsComboBox.SelectedIndex = idx;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private DevicesGroupHeader? SelectedGroup => GroupsComboBox.SelectedItem as DevicesGroupHeader;

    private DeviceConfigDtoBase? SelectedDevice => (DevicesComboBox.SelectedItem as DeviceRow)?.Device;

    private async Task LoadGroupDevicesAsync(long? groupId)
    {
        try
        {
            DevicesComboBox.ItemsSource = null;

            if(groupId is null) return;

            var devices = await _groupRepository!.GetDevicesAsync(groupId.Value);
            var rows = devices.Select(d => new DeviceRow(d)).ToList();

            DevicesComboBox.ItemsSource = rows;
            DevicesComboBox.SelectedIndex = rows.Count > 0 ? 0 : -1;
        }
        catch(Exception ex)
        {
            await Msg("Не удалось загрузить устройства группы:\r\n" + ex.Message, "Ошибка");
        }
    }

    private void UpdateButtonsState()
    {
        DeleteButton.IsEnabled = SelectedGroup != null;
    }

    private async Task GroupsSelectionChangedAsync()
    {
        if(_loading) return;

        await LoadGroupDevicesAsync(SelectedGroup?.Id);
        UpdateButtonsState();
    }

    private async Task CreateGroupAsync()
    {
        string? name = await AskGroupName("");
        if(string.IsNullOrWhiteSpace(name))
            return;

        try
        {
            CreateButton.IsEnabled = false;

            long? existing = await _groupRepository!.FindGroupIdByNameAsync(name);
            if(existing != null)
            {
                await Msg($"Группа с именем «{name}» уже существует.", "Проверка");
                return;
            }

            long newId = await _groupRepository.SaveAsync(new DevicesGroupDto { Name = name });
            await ReloadAsync(newId);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось создать группу:\r\n" + ex.Message, "Ошибка");
        }
        finally
        {
            CreateButton.IsEnabled = true;
        }
    }

    private async Task<string?> AskGroupName(string initial)
    {
        var vm = new AdlpdsConfig.ViewModels.GroupNameDialogViewModel(
            AdlpdsConfig.Infrastructure.AppServices.Dialogs, initial);
        return await AdlpdsConfig.Infrastructure.AppServices.Dialogs.ShowDialogAsync(vm) ? vm.GroupName : null;
    }

    private async Task DeleteGroupAsync()
    {
        var sel = SelectedGroup;
        if(sel == null) return;

        bool yes = await Dialogs.Confirm(this,
            $"Удалить группу «{sel.Name}»?\r\n" +
            "Устройства из неё удалены не будут.",
            "Подтверждение");
        if(!yes) return;

        try
        {
            DeleteButton.IsEnabled = false;
            await _groupRepository!.DeleteAsync(sel.Id);
            await ReloadAsync();
        }
        catch(Exception ex)
        {
            await Msg("Не удалось удалить группу:\r\n" + ex.Message, "Ошибка");
        }
        finally
        {
            DeleteButton.IsEnabled = true;
        }
    }

    /// <summary>Открывает окно редактирования, подходящее типу устройства.</summary>
    private async Task<bool> EditDeviceDialogAsync(DeviceConfigDtoBase device)
    {
        var sidRecords = await _devicesRepository!.GetListSidsAsync();

        switch(device)
        {
            case NetGateConfigDto ng:
                return await new EditNetGateParametersForm(ng, sidRecords, _devicesRepository).ShowDialog<bool>(this);

            case PuConfigDtoBase pu:
                return await new EditPuParametersForm(pu, sidRecords, _devicesRepository).ShowDialog<bool>(this);

            default:
                return await new EditDeviceParametersForm(device).ShowDialog<bool>(this);
        }
    }

    private async Task CreateDeviceAsync()
    {
        if(SelectedGroup == null)
        {
            await Msg("Сначала выберите группу.", "Ошибка");
            return;
        }

        var dlg = new CreateDeviceForm();
        if(!await dlg.ShowDialog<bool>(this))
            return;

        DeviceConfigDtoBase? newDevice = dlg.CreatedDevice;
        if(newDevice == null)
        {
            await Msg("Устройство не создано.", "Ошибка");
            return;
        }

        if(!await EditDeviceDialogAsync(newDevice))
            return;

        try
        {
            CreateDeviceButton.IsEnabled = false;
            SetBusy(true);

            long deviceId = await _devicesRepository!.SaveAsync(newDevice);
            newDevice.Id = deviceId;

            DevicesGroupDto? groupDto = await _groupRepository!.LoadAsync(SelectedGroup.Id);
            if(groupDto == null)
            {
                await Msg("Группа не найдена в БД.", "Ошибка");
                return;
            }

            if(!groupDto.DeviceIds.Contains(deviceId))
                groupDto.DeviceIds.Add(deviceId);

            await _groupRepository.SaveAsync(groupDto);
            await ReorderAllDevicesAsync();
            await ReloadAsync(SelectedGroup.Id);

            await Msg("Устройство успешно добавлено и прикреплено к группе.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg($"Ошибка при сохранении: {ex.Message}", "Ошибка");
        }
        finally
        {
            CreateDeviceButton.IsEnabled = true;
            SetBusy(false);
        }
    }

    private async Task DeleteDeviceAsync()
    {
        var selectedGroup = SelectedGroup;
        var device = SelectedDevice;

        if(selectedGroup == null || device == null)
        {
            await Msg("Выберите группу и устройство.", "Ошибка");
            return;
        }

        bool yes = await Dialogs.Confirm(this,
            $"Удалить устройство «{device.Name} ({device.Mac})» полностью?\r\n" +
            "Оно будет убрано из группы и удалено из БД.",
            "Подтверждение");
        if(!yes) return;

        try
        {
            DeleteDeviceButton.IsEnabled = false;
            SetBusy(true);

            var groupDto = await _groupRepository!.LoadAsync(selectedGroup.Id);
            if(groupDto != null && groupDto.DeviceIds.Remove(device.Id))
                await _groupRepository.SaveAsync(groupDto);

            await _devicesRepository!.DeleteAsync(device.Id);
            await ReorderAllDevicesAsync();
            await ReloadAsync(selectedGroup.Id);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось удалить устройство:\r\n" + ex.Message, "Ошибка");
        }
        finally
        {
            DeleteDeviceButton.IsEnabled = true;
            SetBusy(false);
        }
    }

    private async Task LoadDevicesFromFilesAsync()
    {
        var files = await FileDialogs.OpenFiles(this, "Загрузить устройства", true, FileDialogs.Json);
        if(files.Count == 0) return;

        try
        {
            SetBusy(true);

            long targetGroupId;
            var currentGroup = SelectedGroup;

            if(currentGroup != null)
            {
                targetGroupId = currentGroup.Id;
            }
            else
            {
                const string importGroupName = "Импорт";
                long? existing = await _groupRepository!.FindGroupIdByNameAsync(importGroupName);
                targetGroupId = existing ?? await _groupRepository.SaveAsync(
                    new DevicesGroupDto { Name = importGroupName });
            }

            var groupDto = await _groupRepository!.LoadAsync(targetGroupId)
                           ?? new DevicesGroupDto { Id = targetGroupId };
            groupDto.DeviceIds ??= new List<long>();

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            int imported = 0;
            int failed = 0;
            int cancelled = 0;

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

                    var editDlg = new EditDeviceParametersForm(device);
                    bool ok = await editDlg.ShowDialog<bool>(this);

                    if(!ok)
                    {
                        cancelled++;
                        continue;
                    }

                    DeviceConfigDtoBase editedDevice = editDlg.CurrentDevice;

                    editedDevice.Id = 0;
                    long deviceId = await _devicesRepository!.SaveAsync(editedDevice);
                    editedDevice.Id = deviceId;

                    if(!groupDto.DeviceIds.Contains(deviceId))
                        groupDto.DeviceIds.Add(deviceId);

                    imported++;
                }
                catch(Exception ex)
                {
                    failed++;
                    System.Diagnostics.Debug.WriteLine($"Ошибка импорта файла {file.Name}: {ex.Message}");
                }
            }

            await _groupRepository.SaveAsync(groupDto);

            await ReorderAllDevicesAsync();
            await ReloadAsync(targetGroupId);

            string msg = $"Загружено устройств: {imported}.";
            if(cancelled > 0) msg += $"\nОтменено пользователем: {cancelled}.";
            if(failed > 0) msg += $"\nНе удалось загрузить: {failed}.";

            SetBusy(false);
            await Msg(msg, "Загрузка завершена");
        }
        catch(Exception ex)
        {
            SetBusy(false);
            await Msg("Ошибка загрузки: " + ex.Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Заполняет обязательные поля Name и DeviceType, если они пусты.
    /// DeviceType извлекается из имени файла (например, Config_IKB_... → IKB).
    /// </summary>
    private void NormalizeDevice(DeviceConfigDtoBase device, string fileName)
    {
        if(string.IsNullOrWhiteSpace(device.Name))
        {
            device.Name = !string.IsNullOrWhiteSpace(fileName)
                ? fileName
                : (!string.IsNullOrWhiteSpace(device.Mac) ? device.Mac : "Device");
        }
    }

    /// <summary>
    /// Пересчитывает поле Block у всех устройств: сначала по порядку типов,
    /// внутри типа — по имени. Block идёт подряд: 1, 2, 3, ...
    /// </summary>
    private async Task ReorderAllDevicesAsync()
    {
        var headers = await _devicesRepository!.GetAllHeadersAsync();
        if(headers == null || headers.Count == 0) return;

        var sorted = headers
            .OrderBy(h => DeviceTypeOrder.TryGetValue(h.DeviceType ?? "", out int order)
                          ? order
                          : int.MaxValue)
            .ThenBy(h => h.DeviceType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int baseChannel = 1;
        int block = 1;

        foreach(var h in sorted)
        {
            var dto = await _devicesRepository.LoadAsync(h.Id);
            if(dto == null) { block++; continue; }

            dto.Block = block;

            int channelCount = 0;

            switch(dto)
            {
                case ExecConfigDto exec:
                    channelCount = exec.Channels?.Count ?? 0;
                    if(channelCount == 0)
                        channelCount = LiveConfigDefaults.ChannelsPerBlock;

                    if(exec.Channels != null)
                    {
                        foreach(var ch in exec.Channels)
                        {
                            ch.GlobalIndex = baseChannel + (ch.Local - 1);
                            ch.Name = $"Канал {baseChannel + (ch.Local - 1)}";
                        }
                    }

                    exec.BaseChannel = baseChannel.ToString();
                    break;

                // Все варианты ПУ используют общую модель каналов.
                // Раньше здесь обрабатывался только цветной ПУ, из-за чего PU6 и PU black-and-white
                // не получали новые глобальные индексы при пересчёте группы.
                case PuConfigDtoBase pu:
                    channelCount = pu.Channels?.Count ?? 0;
                    if(channelCount == 0)
                        channelCount = LiveConfigDefaults.ChannelsPerBlock;

                    if(pu.Channels != null)
                    {
                        foreach(var ch in pu.Channels)
                        {
                            ch.Index = baseChannel + (ch.Local - 1);
                            ch.Name = $"Канал {baseChannel + (ch.Local - 1)}";
                        }
                    }
                    break;

                // NetGate использует отдельный диапазон каналов отображения.
                case NetGateConfigDto gate:
                    channelCount = gate.Channels?.Count ?? 0;
                    if(channelCount == 0)
                        channelCount = LiveConfigDefaults.GateChannels;

                    if(gate.Channels != null)
                    {
                        foreach(var ch in gate.Channels)
                        {
                            ch.Index = baseChannel + (ch.Local - 1);
                            ch.Name = $"Линия {baseChannel + (ch.Local - 1)}";
                        }
                    }
                    break;
            }

            await _devicesRepository.SaveAsync(dto);

            baseChannel += channelCount;
            block++;
        }
    }

    private async Task EditDeviceAsync()
    {
        var selectedGroup = SelectedGroup;
        var device = SelectedDevice;

        if(selectedGroup == null || device == null)
        {
            await Msg("Выберите устройство для редактирования.", "Ошибка");
            return;
        }

        try
        {
            EditButton.IsEnabled = false;
            SetBusy(true);

            var freshDevice = await _devicesRepository!.LoadAsync(device.Id);
            if(freshDevice == null)
            {
                await Msg("Устройство не найдено в БД.", "Ошибка");
                return;
            }

            bool editOk = await EditDeviceDialogAsync(freshDevice);

            if(!editOk)
                return;

            await _devicesRepository.SaveAsync(freshDevice);

            await ReorderAllDevicesAsync();
            await ReloadAsync(selectedGroup.Id);

            await Msg("Изменения сохранены.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка при редактировании: " + ex.Message, "Ошибка");
        }
        finally
        {
            EditButton.IsEnabled = true;
            SetBusy(false);
        }
    }

    private async Task RefreshAsync()
    {
        try
        {
            RefreshButton.IsEnabled = false;
            SetBusy(true);

            await ReorderAllDevicesAsync();
            await ReloadAsync(SelectedGroup?.Id);

            await Msg("Сортировка завершена. Поле Block обновлено.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка при обновлении: " + ex.Message, "Ошибка");
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            SetBusy(false);
        }
    }

    private async Task LoadGroupFromFileAsync()
    {
        var file = await FileDialogs.OpenFile(this, "Загрузить группу", FileDialogs.Json);
        if(file == null) return;

        try
        {
            SetBusy(true);

            string json = await FileDialogs.ReadAllText(file);

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var package = JsonSerializer.Deserialize<DevicesGroupPackage>(json, options);

            if(package == null || string.IsNullOrWhiteSpace(package.GroupName))
            {
                await Msg("Некорректный файл JSON.", "Ошибка");
                return;
            }

            // Проверяем, существует ли группа с таким именем
            long? existingGroupId = await _groupRepository!.FindGroupIdByNameAsync(package.GroupName);
            long groupId;

            if(existingGroupId != null)
            {
                bool yes = await Dialogs.Confirm(this,
                    $"Группа «{package.GroupName}» уже существует. Перезаписать?", "Вопрос");
                if(!yes) return;

                groupId = existingGroupId.Value;
                var existingGroup = await _groupRepository.LoadAsync(groupId);
                if(existingGroup != null)
                {
                    existingGroup.DeviceIds.Clear();
                    await _groupRepository.SaveAsync(existingGroup);
                }
            }
            else
            {
                groupId = await _groupRepository.SaveAsync(new DevicesGroupDto { Name = package.GroupName });
            }

            var groupDto = await _groupRepository.LoadAsync(groupId)
                           ?? new DevicesGroupDto { Id = groupId, Name = package.GroupName };
            groupDto.DeviceIds ??= new List<long>();

            foreach(var device in package.Devices)
            {
                device.Id = 0;
                long deviceId = await _devicesRepository!.SaveAsync(device);
                device.Id = deviceId;

                if(!groupDto.DeviceIds.Contains(deviceId))
                    groupDto.DeviceIds.Add(deviceId);
            }

            await _groupRepository.SaveAsync(groupDto);
            await ReloadAsync(groupId);
            await Msg("Группа успешно загружена.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка загрузки: " + ex.Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SaveGroupToFileAsync()
    {
        var selectedGroup = SelectedGroup;
        if(selectedGroup == null)
        {
            await Msg("Выберите группу для сохранения.", "Ошибка");
            return;
        }

        var file = await FileDialogs.SaveFile(this, "Сохранить группу", $"{selectedGroup.Name}.json", "json", FileDialogs.Json);
        if(file == null) return;

        try
        {
            SetBusy(true);

            var devices = await _groupRepository!.GetDevicesAsync(selectedGroup.Id);

            var package = new DevicesGroupPackage
            {
                GroupName = selectedGroup.Name,
                Devices = devices
            };

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            await FileDialogs.WriteAllText(file, JsonSerializer.Serialize(package, options));

            await Msg("Группа успешно сохранена в JSON.", "Успех");
        }
        catch(Exception ex)
        {
            await Msg("Ошибка сохранения: " + ex.Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>Переименование выбранной группы.</summary>
    private async Task EditGroupAsync()
    {
        var selected = SelectedGroup;
        if(selected == null)
        {
            await Msg("Сначала выберите группу.", "Ошибка");
            return;
        }

        string? newName = (await AskGroupName(selected.Name ?? ""))?.Trim();
        if(string.IsNullOrWhiteSpace(newName))
            return;

        if(string.Equals(newName, selected.Name, StringComparison.Ordinal))
            return;

        try
        {
            EditGroupButton.IsEnabled = false;
            SetBusy(true);

            long? existingId = await _groupRepository!.FindGroupIdByNameAsync(newName);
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

            await ReloadAsync(selected.Id);
        }
        catch(Exception ex)
        {
            await Msg("Не удалось переименовать группу:\r\n" + ex.Message, "Ошибка");
        }
        finally
        {
            EditGroupButton.IsEnabled = true;
            SetBusy(false);
        }
    }
}

public class DevicesGroupPackage
{
    public string GroupName { get; set; } = "";
    public List<DeviceConfigDtoBase> Devices { get; set; } = new();
}
