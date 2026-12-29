using ADL.Server.Authorization;
using ADL.Server.Components.Dialogs;
using ADL.Server.Services;
using Microsoft.JSInterop;
using MudBlazor;
using System.Text;
using System.Collections.Concurrent;

namespace ADL.Server.Components.Pages;

/// <summary>
/// Страница реестра обнаруженных устройств ADL.
/// </summary>
public partial class Devices
{
    /// <summary>
    /// Время, в течение которого устройство остаётся в реестре после потери связи.
    /// </summary>
    private static readonly TimeSpan OfflineRetention = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Строки таблицы. Список заменяется только при изменении видимых данных.
    /// </summary>
    private List<DeviceRow> _devices = new();

    /// <summary>
    /// Последние известные данные устройств, включая время последнего обнаружения.
    /// </summary>
    private readonly Dictionary<string, CachedDevice> _deviceCache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Устройства, для которых уже выполняется чтение MAC через ADLPDS.</summary>
    private readonly ConcurrentDictionary<string, byte> _macReadsInProgress =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Время следующей повторной попытки, если устройство не вернуло MAC.</summary>
    private readonly ConcurrentDictionary<string, DateTime> _macReadRetryAfter =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan MacReadRetryInterval = TimeSpan.FromSeconds(30);

    private bool _running;
    private bool _canViewConfig;
    private bool _canExportConfig;
    private string? _lastRuntimeError;

    private CancellationTokenSource? _cts;
    private Task? _refreshTask;

    /// <summary>
    /// Загружает разрешения и первоначальное состояние реестра.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        _canViewConfig = await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigView);
        _canExportConfig =
            _canViewConfig &&
            await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigExport);

        _lastRuntimeError = Runtime.LastError;

        _cts = new CancellationTokenSource();
        RefreshSnapshot();
        _refreshTask = RefreshLoopAsync(_cts.Token);
    }

    /// <summary>
    /// Периодически обновляет реестр. Повторный рендер происходит только при изменениях.
    /// </summary>
    private async Task RefreshLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await InvokeAsync(() =>
                {
                    var runtimeError = Runtime.LastError;
                    var errorChanged = !string.Equals(
                        _lastRuntimeError,
                        runtimeError,
                        StringComparison.Ordinal);

                    _lastRuntimeError = runtimeError;

                    if (RefreshSnapshot() || errorChanged)
                        StateHasChanged();
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Страница закрыта.
        }
        catch (ObjectDisposedException)
        {
            // Источник отмены уже освобождён.
        }
    }

    /// <summary>
    /// Обновляет кэш и формирует стабильный упорядоченный список строк.
    /// </summary>
    /// <returns>true, если изменилось хотя бы одно отображаемое значение.</returns>
    private bool RefreshSnapshot()
    {
        var now = DateTime.UtcNow;
        var previousRunning = _running;
        _running = Runtime.IsRunning;

        var currentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var device in Runtime.GetDevices())
        {
            var key = GetDeviceKey(device);
            currentKeys.Add(key);

            if(string.IsNullOrWhiteSpace(device.MacAddress))
                QueueMacAddressRead(device, key);

            if (_deviceCache.TryGetValue(key, out var cached))
            {
                cached.Device = device;
                cached.LastSeenUtc = now;
                cached.IsOnline = true;
            }
            else
            {
                _deviceCache[key] = new CachedDevice
                {
                    Device = device,
                    LastSeenUtc = now,
                    IsOnline = true
                };
            }
        }

        foreach (var pair in _deviceCache.ToArray())
        {
            if (currentKeys.Contains(pair.Key))
                continue;

            pair.Value.IsOnline = false;

            if (now - pair.Value.LastSeenUtc >= OfflineRetention)
                _deviceCache.Remove(pair.Key);
        }

        var nextRows = _deviceCache
            .Select(pair => new DeviceRow(pair.Key, pair.Value.Device, pair.Value.IsOnline))
            .OrderBy(row => row.Device.Address, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Device.Port)
            .ThenBy(row => row.Device.Block)
            .ToList();

        var changed = previousRunning != _running || !RowsEqual(_devices, nextRows);

        if (changed)
            _devices = nextRows;

        return changed;
    }

    /// <summary>
    /// Запускает однократное чтение MAC-адреса, если его ещё нет в снимке устройства.
    /// </summary>
    private void QueueMacAddressRead(DeviceSnapshot device, string key)
    {
        if(_cts is null || _cts.IsCancellationRequested)
            return;

        if(_macReadRetryAfter.TryGetValue(key, out var retryAfter))
        {
            if(retryAfter > DateTime.UtcNow)
                return;

            _macReadRetryAfter.TryRemove(key, out _);
        }

        if(!_macReadsInProgress.TryAdd(key, 0))
            return;

        _ = ReadMacAddressAsync(device, key, _cts.Token);
    }

    private async Task ReadMacAddressAsync(
        DeviceSnapshot device,
        string key,
        CancellationToken cancellationToken)
    {
        try
        {
            var (mac, _) = await Runtime.ReadDeviceMacAddressAsync(
                device.Address,
                device.Port,
                cancellationToken);

            if(!string.IsNullOrWhiteSpace(mac))
                Runtime.RegisterDeviceMac(device.Uuid, device.Block, mac);
            else
                _macReadRetryAfter[key] = DateTime.UtcNow.Add(MacReadRetryInterval);

            await InvokeAsync(() =>
            {
                if(RefreshSnapshot())
                    StateHasChanged();
            });
        }
        catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested)
        {
            // Страница закрыта.
        }
        catch(ObjectDisposedException)
        {
            // Компонент уже освобождён.
        }
        catch
        {
            _macReadRetryAfter[key] = DateTime.UtcNow.Add(MacReadRetryInterval);
        }
        finally
        {
            _macReadsInProgress.TryRemove(key, out _);
        }
    }

    /// <summary>
    /// Принудительно обновляет таблицу по нажатию кнопки.
    /// </summary>
    private Task Refresh()
    {
        _lastRuntimeError = Runtime.LastError;
        RefreshSnapshot();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Создаёт стабильный ключ устройства из IP-адреса, порта и блока.
    /// </summary>
    private static string GetDeviceKey(DeviceSnapshot device)
    {
        return $"{device.Address}|{device.Port}|{device.Block}";
    }

    /// <summary>
    /// Сравнивает только поля, отображаемые в таблице.
    /// </summary>
    private static bool RowsEqual(
        IReadOnlyList<DeviceRow> left,
        IReadOnlyList<DeviceRow> right)
    {
        if (left.Count != right.Count)
            return false;

        for (var i = 0; i < left.Count; i++)
        {
            var a = left[i];
            var b = right[i];

            if (!string.Equals(a.Key, b.Key, StringComparison.OrdinalIgnoreCase) ||
                a.IsOnline != b.IsOnline ||
                !string.Equals(a.Device.Address, b.Device.Address, StringComparison.OrdinalIgnoreCase) ||
                a.Device.Port != b.Device.Port ||
                !string.Equals(a.Device.Type, b.Device.Type, StringComparison.Ordinal) ||
                a.Device.SystemId != b.Device.SystemId ||
                a.Device.Uuid != b.Device.Uuid ||
                !string.Equals(a.Device.MacAddress, b.Device.MacAddress, StringComparison.OrdinalIgnoreCase) ||
                a.Device.Block != b.Device.Block)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Открывает окно конфигурации выбранного устройства.
    /// </summary>
    private async Task OpenConfig(DeviceSnapshot device)
    {
        if (!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigView))
        {
            Snackbar.Add(
                "Недостаточно прав для чтения конфигурации устройства.",
                Severity.Error);
            return;
        }

        var parameters = new DialogParameters
        {
            [nameof(DeviceConfigDialog.Device)] = device
        };

        var options = new DialogOptions
        {
            FullWidth = true,
            MaxWidth = MaxWidth.ExtraLarge,
            CloseOnEscapeKey = true
        };

        await DialogService.ShowAsync<DeviceConfigDialog>(
            $"Конфигурация {device.Type}",
            parameters,
            options);
    }

    /// <summary>
    /// Экспортирует конфигурацию устройства в файл с расширением его типа.
    /// </summary>
    private async Task ExportConfig(DeviceSnapshot device)
    {
        if (!await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigView) ||
            !await PermissionGate.IsAllowedAsync(AdlPermissions.ConfigExport))
        {
            Snackbar.Add(
                "Недостаточно прав для экспорта конфигурации устройства.",
                Severity.Error);
            return;
        }

        try
        {
            var export = await ConfigFileService.ExportAsync(device);
            var bytes = Encoding.UTF8.GetBytes(export.Json);

            await using var stream = new MemoryStream(bytes);
            using var streamReference = new DotNetStreamReference(stream);

            await JS.InvokeVoidAsync(
                "adlDownload.downloadFromStream",
                export.FileName,
                streamReference);

            Snackbar.Add(
                $"Конфигурация экспортирована: {export.FileName}",
                Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(
                $"Не удалось экспортировать конфигурацию: {ex.GetBaseException().Message}",
                Severity.Error);
        }
    }

    /// <summary>
    /// Останавливает фоновое обновление при уходе со страницы.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_cts is null)
            return;

        await _cts.CancelAsync();

        if (_refreshTask is not null)
        {
            try
            {
                await _refreshTask;
            }
            catch (OperationCanceledException)
            {
                // Ожидаемая отмена фонового обновления.
            }
        }

        _cts.Dispose();
    }

    /// <summary>
    /// Строка реестра устройства с состоянием доступности.
    /// </summary>
    private sealed record DeviceRow(string Key, DeviceSnapshot Device, bool IsOnline);

    /// <summary>
    /// Кэш последнего известного состояния устройства.
    /// </summary>
    private sealed class CachedDevice
    {
        public required DeviceSnapshot Device { get; set; }
        public DateTime LastSeenUtc { get; set; }
        public bool IsOnline { get; set; }
    }
}
