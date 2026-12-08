using ADL.Server.Authorization;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using System.Text.RegularExpressions;

namespace ADL.Server.Components.Dialogs.Identity;

/// <summary>Веб-версия ListUuidManagerForm: список UUID для SID/типа и создание по SN.</summary>
public partial class UuidManagerDialog
{
    private static readonly Regex SnRegex = new("^SN :\\d{3}-\\d{4}-\\d{6}$", RegexOptions.Compiled);

    [Inject] private DeviceConfigRepository Repository { get; set; } = default!;
    [Inject] private PermissionGate PermissionGate { get; set; } = default!;
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter, EditorRequired] public string Sid { get; set; } = string.Empty;
    [Parameter, EditorRequired] public string ConfigType { get; set; } = string.Empty;
    [Parameter] public string SidCaption { get; set; } = string.Empty;

    private List<ListUuidEntity> _items = new();
    private string _sn = string.Empty;
    private string? _message;
    private Severity _severity = Severity.Info;
    private bool _canManage;
    private bool _saving;

    protected override async Task OnInitializedAsync()
    {
        if (!await PermissionGate.IsAllowedAsync(AdlPermissions.UuidView))
        {
            _message = "Недостаточно прав для просмотра справочника UUID.";
            _severity = Severity.Error;
            return;
        }

        if (!Repository.SupportsListUuid)
        {
            _message = "Справочник UUID доступен только при подключении к MySQL.";
            _severity = Severity.Warning;
            return;
        }

        _canManage = await PermissionGate.IsAllowedAsync(AdlPermissions.UuidManage);
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        try
        {
            _items = await Repository.GetListUuidsAsync(Sid, ConfigType);
        }
        catch (Exception ex)
        {
            _message = $"Не удалось загрузить справочник UUID: {ex.GetBaseException().Message}";
            _severity = Severity.Error;
        }
    }

    private async Task CreateAsync()
    {
        if (!_canManage || _saving)
            return;

        _sn = _sn.Trim();
        if (!IsValidSn(_sn))
        {
            _message = "Введите SN полностью в формате SN :NNN-NNNN-NNNNNN.";
            _severity = Severity.Warning;
            return;
        }

        _saving = true;
        try
        {
            var created = await Repository.CreateListUuidAsync(Sid, ConfigType, _sn);
            _items = await Repository.GetListUuidsAsync(Sid, ConfigType);
            _message = $"Создан UUID: {created.PkListUuid}";
            _severity = Severity.Success;
            MudDialog.Close(DialogResult.Ok(created.PkListUuid));
        }
        catch (Exception ex)
        {
            _message = $"Не удалось создать UUID: {ex.GetBaseException().Message}";
            _severity = Severity.Error;
        }
        finally
        {
            _saving = false;
        }
    }

    private static bool IsValidSn(string? value) =>
        !string.IsNullOrWhiteSpace(value) && SnRegex.IsMatch(value.Trim());

    private void Cancel() => MudDialog.Cancel();
}
