using Adl.Server.Services.Network;
using AdlpLib.Persistence;
using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using ADL.Server.Authorization;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace ADL.Server.Components.Pages;

/// <summary>
/// Страница выбора сетевого интерфейса для сетевого ядра ADL.
/// </summary>
public partial class Network
{
    [Inject]
    private PermissionGate PermissionGate { get; set; } = default!;

    [Inject]
    private IDbContextFactory<AdlpDbContext> DbFactory { get; set; } = default!;

    private List<MacAddressRangeEntity> _macAddressRanges = new();
    private string? _macAddressRangesError;

    /// <summary>
    /// Список обнаруженных сетевых интерфейсов с IPv4-адресами.
    /// </summary>
    private List<NetworkInterfaceInfo> _interfaces = new();

    /// <summary>
    /// Сохранённые настройки сетевого интерфейса.
    /// </summary>
    private NetworkSettings _settings = new();

    /// <summary>
    /// Ключ выбранного интерфейса. Обновляется непосредственно обработчиком нажатия строки.
    /// </summary>
    private string? _selectedKey;

    /// <summary>
    /// Возвращает выбранный интерфейс по ключу.
    /// </summary>
    private NetworkInterfaceInfo? SelectedInterface =>
        _interfaces.FirstOrDefault(item => IsSelected(item));

    /// <summary>
    /// Признак загрузки данных страницы.
    /// </summary>
    private bool _loading = true;

    /// <summary>
    /// Признак выполнения сохранения настроек.
    /// </summary>
    private bool _saving;

    /// <summary>
    /// Текст сообщения для пользователя.
    /// </summary>
    private string? _message;

    /// <summary>
    /// Тип сообщения для отображения в MudAlert.
    /// </summary>
    private Severity _messageSeverity = Severity.Info;

    /// <summary>
    /// Загружает список интерфейсов и ранее сохранённые настройки.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        await LoadData();
        await LoadMacAddressRangesAsync();
    }

    /// <summary>
    /// Обновляет список интерфейсов и синхронизирует выбор с сохранёнными настройками.
    /// </summary>
    private async Task LoadData()
    {
        _loading = true;

        try
        {
            _settings = await SettingsStore.LoadAsync();
            _interfaces = NetworkService.GetInterfaces().ToList();
            _selectedKey = null;

            if (_settings.IsConfigured && !_settings.IsAutomatic)
            {
                var savedInterface = NetworkService.Find(
                    _settings.InterfaceId!,
                    _settings.IPv4Address!);

                if (savedInterface is not null)
                    _selectedKey = GetKey(savedInterface);
            }
        }
        catch (Exception ex)
        {
            _message = $"Не удалось загрузить сетевые интерфейсы: {ex.GetBaseException().Message}";
            _messageSeverity = Severity.Error;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Загружает разрешённые диапазоны MAC непосредственно из общей БД.</summary>
    private async Task LoadMacAddressRangesAsync()
    {
        try
        {
            await using var db = await DbFactory.CreateDbContextAsync();
            _macAddressRanges = await db.MacAddressRanges
                .AsNoTracking()
                .OrderBy(x => x.Id)
                .ToListAsync();
            _macAddressRangesError = null;
        }
        catch(Exception ex)
        {
            _macAddressRangesError = $"Не удалось прочитать MacAddressRanges: {ex.GetBaseException().Message}";
            _macAddressRanges = new();
        }
    }

    /// <summary>
    /// Обновляет список сетевых интерфейсов.
    /// </summary>
    private async Task RefreshInterfaces()
    {
        _message = null;
        await LoadData();
    }

    /// <summary>
    /// Форматирует 48-битный MAC-адрес в стандартный шестибайтовый формат.
    /// </summary>
    private static string FormatMacAddress(long address)
    {
        if(address < 0 || address > 0xFFFFFFFFFFFFL)
            return address.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var hex = address.ToString("X12", System.Globalization.CultureInfo.InvariantCulture);
        return string.Join(":", Enumerable.Range(0, 6)
            .Select(index => hex.Substring(index * 2, 2)));
    }

    /// <summary>
    /// Создаёт уникальный ключ из идентификатора интерфейса и его IPv4-адреса.
    /// </summary>
    private static string GetKey(NetworkInterfaceInfo item)
    {
        return $"{item.Id}|{item.AddressText}";
    }

    /// <summary>
    /// Проверяет, является ли переданный интерфейс выбранным.
    /// </summary>
    private bool IsSelected(NetworkInterfaceInfo item)
    {
        return string.Equals(GetKey(item), _selectedKey, StringComparison.Ordinal);
    }

    /// <summary>
    /// Выбирает интерфейс по нажатию на всю строку.
    /// </summary>
    private void SelectInterface(NetworkInterfaceInfo item)
    {
        _selectedKey = GetKey(item);
        _message = null;
    }

    /// <summary>
    /// Проверяет выбранный интерфейс и применяет сетевые настройки ADL.
    /// </summary>
    private async Task SaveSettings()
    {
        if (_saving)
            return;

        var l2Only = _settings.DiscoveryMode == DeviceDiscoveryMode.L2;
        var selected = l2Only ? null : SelectedInterface;

        if (!l2Only && selected is null)
            return;

        _saving = true;
        _message = null;

        try
        {
            if (!await PermissionGate.IsAllowedAsync(AdlPermissions.ServerNetworkManage))
            {
                _message = "Недостаточно прав для изменения сетевых настроек сервера.";
                _messageSeverity = Severity.Error;
                return;
            }

            NetworkSettings settings;
            NetworkInterfaceInfo? current = null;

            if (l2Only)
            {
                // В L2-режиме интерфейс не выбирается вручную:
                // UDP-ядро привязывается к 0.0.0.0, а SharpPcap захватывает все активные адаптеры.
                settings = new NetworkSettings
                {
                    InterfaceId = null,
                    IPv4Address = "0.0.0.0",
                    DiscoveryMode = DeviceDiscoveryMode.L2,
                    DiscoveryInterface = null
                };
            }
            else
            {
                if (selected is null || !selected.IsOperational)
                {
                    _message = "Выбранный интерфейс отключён. Выберите подключённый интерфейс.";
                    _messageSeverity = Severity.Warning;
                    return;
                }

                current = NetworkService.Find(selected.Id, selected.AddressText);

                if (current is null || !current.IsOperational)
                {
                    _message = "Сетевой интерфейс больше недоступен. Обновите список.";
                    _messageSeverity = Severity.Error;
                    return;
                }

                settings = new NetworkSettings
                {
                    InterfaceId = current.Id,
                    IPv4Address = current.AddressText,
                    DiscoveryMode = _settings.DiscoveryMode,
                    DiscoveryInterface = null
                };
            }

            var started = await Runtime.ApplyNetworkSettingsAsync(settings);

            if (!started)
            {
                _message = Runtime.LastError ?? "Не удалось запустить сетевое ядро ADL.";
                _messageSeverity = Severity.Error;
                return;
            }

            await DiscoveryService.ApplySettingsAsync(settings);

            _settings = settings;
            _selectedKey = current is null ? null : GetKey(current);

            var runtimeTarget = settings.IsAutomatic
                ? "на всех интерфейсах"
                : $"на {Runtime.ActiveIp}";

            if (settings.DiscoveryMode != DeviceDiscoveryMode.Udp &&
                !string.IsNullOrWhiteSpace(DiscoveryService.LastError))
            {
                _message = $"Сетевое ядро ADL запущено {runtimeTarget}. L2-обнаружение: {DiscoveryService.LastError}";
                _messageSeverity = Severity.Warning;
            }
            else
            {
                _message = $"Сетевое ядро ADL запущено {runtimeTarget}.";
                _messageSeverity = Severity.Success;
            }
        }
        catch (Exception ex)
        {
            _message = $"Ошибка сохранения настроек: {ex.GetBaseException().Message}";
            _messageSeverity = Severity.Error;
        }
        finally
        {
            _saving = false;
        }
    }    }
}
