using ADL.Server.Authorization;
using ADL.Server.Services;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace ADL.Server.Components.Dialogs.Identity;

/// <summary>
/// Веб-панель выбора SID/UUID из справочников и синхронизации идентификаторов устройства.
/// Повторяет сценарии fConfSaver: чтение идентификаторов, поиск UUID, согласование SID,
/// предложение регистрации отсутствующих значений и управление справочниками.
/// </summary>
public partial class DeviceIdentityPanel
{
    [Inject] private DeviceConfigRepository Repository { get; set; } = default!;
    [Inject] private PermissionGate PermissionGate { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;

    [Parameter, EditorRequired]
    public DeviceSnapshot Device { get; set; } = default!;

    [Parameter, EditorRequired]
    public DeviceParameters Parameters { get; set; } = default!;

    [Parameter]
    public string? InitialPkListSid { get; set; }

    [Parameter]
    public string? InitialPkListUuid { get; set; }

    [Parameter]
    public EventCallback<DeviceIdentitySelection> SelectionChanged { get; set; }

    private List<ListSidEntity> _sidItems = new();
    private List<ListUuidEntity> _uuidItems = new();
    private string? _selectedSid;
    private string? _selectedUuid;
    private string? _configType;
    private int? _deviceTypeId;

    private bool _loading = true;
    private bool _initialized;
    private bool _parametersInitialized;
    private bool _supportsSidCatalog;
    private string? _lastInitialPkListSid;
    private string? _lastInitialPkListUuid;
    private bool _canViewSid;
    private bool _canEditIdentity;
    private bool _canViewUuid;
    private bool _canManageSid;
    private bool _canManageUuid;
    private bool _supportsUuid;

    /// <summary>Физический SID устройства, нормализованный в HEX8.</summary>
    private string PhysicalSid =>
        NormalizeSid(Parameters.Sid) ?? Device.SystemId.ToString("X8");

    /// <summary>Физический UUID устройства в стандартном формате D.</summary>
    private string PhysicalUuid =>
        NormalizeUuid(Parameters.Uuid) ??
        (Device.Uuid != Guid.Empty ? Device.Uuid.ToString("D").ToUpperInvariant() : string.Empty);

    private string? _error;
    private string? _warning;
    private string? _info;

    protected override async Task OnInitializedAsync()
    {
        await InitializeAsync();
    }

    /// <summary>
    /// Подхватывает ключи справочников, если пользователь импортировал конфигурацию
    /// уже после открытия диалога устройства.
    /// </summary>
    protected override async Task OnParametersSetAsync()
    {
        if (!_parametersInitialized)
            return;

        bool sidChanged = !string.Equals(
            _lastInitialPkListSid,
            InitialPkListSid,
            StringComparison.OrdinalIgnoreCase);

        bool uuidChanged = !string.Equals(
            _lastInitialPkListUuid,
            InitialPkListUuid,
            StringComparison.OrdinalIgnoreCase);

        if (!sidChanged && !uuidChanged)
            return;

        _lastInitialPkListSid = InitialPkListSid;
        _lastInitialPkListUuid = InitialPkListUuid;

        if (sidChanged)
        {
            if (string.IsNullOrWhiteSpace(InitialPkListSid))
            {
                _selectedSid = null;
                _warning = null;
            }
            else
            {
                string? sidKey = FindSidKey(InitialPkListSid);
                _selectedSid = sidKey;
                _warning = sidKey is null
                    ? $"SID {InitialPkListSid} из импортированной конфигурации отсутствует в справочнике listSID."
                    : null;
            }
        }

        if (uuidChanged)
            await LoadUuidsAsync(InitialPkListUuid);
        else if (sidChanged)
            await LoadUuidsAsync(_selectedUuid);
    }

    /// <summary>
    /// Загружает справочники, сопоставляет идентификаторы устройства с БД
    /// и при необходимости предлагает зарегистрировать отсутствующие записи.
    /// </summary>
    private async Task InitializeAsync()
    {
        if (_initialized)
            return;

        _initialized = true;
        _loading = true;
        _lastInitialPkListSid = InitialPkListSid;
        _lastInitialPkListUuid = InitialPkListUuid;
        try
        {
            _canEditIdentity = await PermissionGate.IsAllowedAsync(AdlPermissions.IdentityEdit);
            _canViewSid = await PermissionGate.IsAllowedAsync(AdlPermissions.SidView);
            _canViewUuid = await PermissionGate.IsAllowedAsync(AdlPermissions.UuidView);
            _canManageSid = await PermissionGate.IsAllowedAsync(AdlPermissions.SidManage);
            _canManageUuid = await PermissionGate.IsAllowedAsync(AdlPermissions.UuidManage);

            if (!await PermissionGate.IsAllowedAsync(AdlPermissions.IdentityView))
            {
                _error = "Недостаточно прав для просмотра идентификаторов устройства.";
                return;
            }

            _configType = ResolveConfigType(Device.Type);
            _supportsSidCatalog = Repository.SupportsListUuid;

            if (_supportsSidCatalog && _canViewSid)
                _sidItems = await Repository.GetListSidsAsync();

            _supportsUuid = _supportsSidCatalog &&
                            _canViewUuid &&
                            !string.IsNullOrWhiteSpace(_configType);

            if (_supportsSidCatalog && _canViewUuid && !string.IsNullOrWhiteSpace(_configType))
            {
                try
                {
                    _deviceTypeId = await Repository.GetTaypeDeviceIdAsync(_configType!);
                    _supportsUuid = true;
                }
                catch (Exception ex)
                {
                    _supportsUuid = false;
                    _info = $"Для типа «{Device.Type}» не настроен тип в справочнике taypeDevices: {ex.GetBaseException().Message}";
                }
            }
            else if (!_supportsSidCatalog)
            {
                _info = "Справочники listSID и listUUID доступны через MySQL. Физические SID и UUID устройства отображаются независимо от справочников.";
            }
            else if (string.IsNullOrWhiteSpace(_configType))
            {
                _info = $"Тип устройства «{Device.Type}» не сопоставлен с ConfigType. Выбор UUID недоступен.";
            }

            string? liveSid = PhysicalSid;
            string? liveUuid = string.IsNullOrWhiteSpace(PhysicalUuid) ? null : PhysicalUuid;
            string? uuidToLookup = liveUuid ?? NormalizeUuid(InitialPkListUuid);

            _selectedSid = _canViewSid
                ? FindSidKey(InitialPkListSid) ?? FindSidKey(liveSid)
                : (string.IsNullOrWhiteSpace(InitialPkListSid) ? liveSid : InitialPkListSid.Trim());
            _selectedUuid = null;

            ListUuidEntity? knownUuid = null;
            if (_supportsUuid && uuidToLookup is not null)
            {
                knownUuid = await Repository.FindListUuidAsync(uuidToLookup);
                if (knownUuid is not null)
                {
                    string dbSid = knownUuid.FkListSid.Trim();
                    if (liveSid is not null && !string.Equals(liveSid, dbSid, StringComparison.OrdinalIgnoreCase))
                    {
                        _warning = $"SystemId устройства ({liveSid}) не совпадает с SID в listUUID ({dbSid}) для UUID {uuidToLookup}. Выбран SID из БД.";
                    }

                    string? dbSidKey = _canViewSid ? FindSidKey(dbSid) : dbSid;
                    if (dbSidKey is null)
                    {
                        _warning = $"Для UUID {knownUuid.PkListUuid} SID {dbSid} не найден в справочнике listSID.";
                        _selectedSid = null;
                        _selectedUuid = null;
                    }
                    else
                    {
                        _selectedSid = dbSidKey;
                        _selectedUuid = knownUuid.PkListUuid.Trim();
                    }
                }
            }

            if (_selectedSid is not null)
                await LoadUuidsAsync(knownUuid?.PkListUuid ?? InitialPkListUuid ?? _selectedUuid ?? liveUuid);

            await NotifySelectionChangedAsync();

            string? effectiveSid = knownUuid?.FkListSid.Trim() ?? liveSid;
            bool sidExists = effectiveSid is not null &&
                (!_canViewSid || _sidItems.Any(x =>
                    string.Equals(x.PkListSid.Trim(), effectiveSid, StringComparison.OrdinalIgnoreCase)));
            bool needSid = _supportsSidCatalog && _canViewSid && effectiveSid is not null && !sidExists;
            bool uuidUsable = _supportsUuid && _deviceTypeId.HasValue && _canViewUuid;
            bool needUuid = uuidUsable && _canViewSid && knownUuid is null;

            if ((needSid || needUuid) && _supportsSidCatalog)
            {
                if ((needSid && !_canManageSid) || (needUuid && !_canManageUuid))
                {
                    _warning = "Идентификаторы устройства отсутствуют в справочниках, но у текущего пользователя нет прав на их регистрацию.";
                }
                else
                {
                    await OfferRegistrationAsync(effectiveSid, liveUuid, sidExists, knownUuid, uuidUsable);
                }
            }
        }
        catch (Exception ex)
        {
            _error = $"Не удалось загрузить справочники SID/UUID: {ex.GetBaseException().Message}";
        }
        finally
        {
            _loading = false;
            _parametersInitialized = true;
        }
    }

    /// <summary>Возвращает код конфигурации для конкретного сетевого имени устройства.</summary>
    private static string? ResolveConfigType(string? deviceType)
    {
        string type = (deviceType ?? string.Empty)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .ToUpperInvariant();

        return type switch
        {
            "PU24" => "PUBW",
            "PU24C" => "PU",
            "IKB24" => "IKB",
            "INDIGATE" => "INDIGATE",
            "DC96" => "DIMCABINET",
            "PU" => "PU",
            "PU6" => "PU6",
            "PUBW" => "PUBW",
            "IKB" => "IKB",
            "EXEC" => "EXEC",
            "DIM220" => "DIM220",
            "DIMCABINET" => "DIMCABINET",
            "NETGATE" => "NETGATE",
            "NETGATE8" => "NETGATE8",
            "MOBIGATE" => "MOBIGATE",
            "PICTGATE" => "PICTGATE",
            _ => null
        };
    }

    private string? FindSidKey(string? sid)
    {
        if (string.IsNullOrWhiteSpace(sid))
            return null;

        string key = sid.Trim();
        return _sidItems.FirstOrDefault(x =>
            string.Equals(x.PkListSid.Trim(), key, StringComparison.OrdinalIgnoreCase))?.PkListSid.Trim();
    }

    private async Task LoadUuidsAsync(string? selectKey)
    {
        _uuidItems.Clear();
        _selectedUuid = null;

        if (!_supportsUuid || string.IsNullOrWhiteSpace(_selectedSid) || string.IsNullOrWhiteSpace(_configType))
        {
            await NotifySelectionChangedAsync();
            return;
        }

        _uuidItems = await Repository.GetListUuidsAsync(_selectedSid!, _configType!);
        if (!string.IsNullOrWhiteSpace(selectKey))
        {
            _selectedUuid = _uuidItems.FirstOrDefault(x =>
                string.Equals(x.PkListUuid.Trim(), selectKey.Trim(), StringComparison.OrdinalIgnoreCase))?.PkListUuid.Trim();
        }

        await NotifySelectionChangedAsync();
    }

    private async Task OnSidChanged(string? sid)
    {
        if (!_canEditIdentity)
            return;

        string? previousUuid = _selectedUuid ?? InitialPkListUuid;
        _selectedSid = string.IsNullOrWhiteSpace(sid) ? null : sid.Trim();
        _selectedUuid = null;
        _warning = null;
        _error = null;

        await LoadUuidsAsync(previousUuid);
    }

    private async Task OnUuidChanged(string? uuid)
    {
        if (!_canEditIdentity)
            return;

        _selectedUuid = string.IsNullOrWhiteSpace(uuid) ? null : uuid.Trim();
        _error = null;
        await NotifySelectionChangedAsync();
    }

    private async Task OpenSidManagerAsync()
    {
        if (!_canViewSid)
            return;

        var parameters = new DialogParameters();
        var options = new DialogOptions { FullWidth = true, MaxWidth = MaxWidth.Medium, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<SidManagerDialog>("Справочник SID", parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: string createdSid })
        {
            _sidItems = await Repository.GetListSidsAsync();
            await OnSidChanged(createdSid);
        }
    }

    private async Task OpenUuidManagerAsync()
    {
        if (!_supportsUuid || string.IsNullOrWhiteSpace(_selectedSid) || string.IsNullOrWhiteSpace(_configType))
            return;

        var parameters = new DialogParameters
        {
            [nameof(UuidManagerDialog.Sid)] = _selectedSid,
            [nameof(UuidManagerDialog.ConfigType)] = _configType,
            [nameof(UuidManagerDialog.SidCaption)] = _sidItems.FirstOrDefault(x => x.PkListSid == _selectedSid)?.NameObjSid ?? _selectedSid
        };
        var options = new DialogOptions { FullWidth = true, MaxWidth = MaxWidth.Medium, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<UuidManagerDialog>("Справочник UUID", parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: string createdUuid })
        {
            await LoadUuidsAsync(createdUuid);
        }
    }

    private async Task OfferRegistrationAsync(
        string? liveSid,
        string? liveUuid,
        bool sidExists,
        ListUuidEntity? knownUuid,
        bool uuidUsable)
    {
        string? configType = _configType;
        int deviceTypeId = _deviceTypeId ?? 0;

        var parameters = new DialogParameters
        {
            [nameof(IdentityRegistrationDialog.DeviceCaption)] = $"{Device.Type} {Device.Address}",
            [nameof(IdentityRegistrationDialog.Sid)] = knownUuid?.FkListSid.Trim() ?? liveSid ?? string.Empty,
            [nameof(IdentityRegistrationDialog.SidInDb)] = sidExists || knownUuid is not null,
            [nameof(IdentityRegistrationDialog.Uuid)] = liveUuid ?? string.Empty,
            [nameof(IdentityRegistrationDialog.UuidInDb)] = knownUuid is not null,
            [nameof(IdentityRegistrationDialog.UuidUsable)] = uuidUsable,
            [nameof(IdentityRegistrationDialog.DeviceTypeId)] = deviceTypeId,
            [nameof(IdentityRegistrationDialog.Note)] = string.Empty,
            [nameof(IdentityRegistrationDialog.CanCreateSid)] = _canManageSid,
            [nameof(IdentityRegistrationDialog.CanCreateUuid)] = _canManageUuid
        };

        var options = new DialogOptions { FullWidth = true, MaxWidth = MaxWidth.Medium, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<IdentityRegistrationDialog>("SID и UUID устройства", parameters, options);
        var result = await dialog.Result;

        if (result is not { Canceled: false, Data: IdentityRegistrationResult registration })
            return;

        try
        {
            await Repository.RegisterDeviceIdentityAsync(
                registration.Sid,
                registration.Uuid,
                configType ?? string.Empty,
                registration.SidName,
                registration.Sn,
                registration.Comment);

            _sidItems = await Repository.GetListSidsAsync();
            _selectedSid = FindSidKey(registration.Sid);
            if (_selectedSid is not null)
                await LoadUuidsAsync(registration.Uuid);

            _info = "Идентификаторы зарегистрированы в справочниках.";
            await NotifySelectionChangedAsync();
        }
        catch (Exception ex)
        {
            _error = $"Не удалось зарегистрировать идентификаторы: {ex.GetBaseException().Message}";
        }
    }

    private async Task NotifySelectionChangedAsync()
    {
        await SelectionChanged.InvokeAsync(new DeviceIdentitySelection(_selectedSid, _selectedUuid));
    }

    private static string? NormalizeSid(string? sid)
    {
        if (string.IsNullOrWhiteSpace(sid))
            return null;

        string value = sid.Trim().ToUpperInvariant();
        return value.Length == 8 && value.All(Uri.IsHexDigit) ? value : null;
    }

    private static string? NormalizeUuid(string? uuid)
    {
        return Guid.TryParse(uuid, out var parsed) && parsed != Guid.Empty
            ? parsed.ToString("D").ToUpperInvariant()
            : null;
    }

}

/// <summary>Выбранные ключи справочников для последующего сохранения вместе с конфигурацией.</summary>
public sealed record DeviceIdentitySelection(string? PkListSid, string? PkListUuid);
