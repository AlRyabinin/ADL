using ADL.Server.Authorization;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace ADL.Server.Components.Dialogs.Identity;

/// <summary>Веб-версия ListSidManagerForm: просмотр listSID и создание записи.</summary>
public partial class SidManagerDialog
{
    [Inject] private DeviceConfigRepository Repository { get; set; } = default!;
    [Inject] private PermissionGate PermissionGate { get; set; } = default!;
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    private List<ListSidEntity> _items = new();
    private string _name = string.Empty;
    private string _comment = string.Empty;
    private string? _message;
    private Severity _severity = Severity.Info;
    private bool _canManage;
    private bool _saving;

    protected override async Task OnInitializedAsync()
    {
        if (!await PermissionGate.IsAllowedAsync(AdlPermissions.SidView))
        {
            _message = "Недостаточно прав для просмотра справочника SID.";
            _severity = Severity.Error;
            return;
        }

        _canManage = await PermissionGate.IsAllowedAsync(AdlPermissions.SidManage) && Repository.SupportsListUuid;
        if (!_canManage && !Repository.SupportsListUuid)
        {
            _message = "Создание SID через штатный триггер справочника доступно только при подключении к MySQL.";
            _severity = Severity.Info;
        }
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        try
        {
            _items = await Repository.GetListSidsAsync();
        }
        catch (Exception ex)
        {
            _message = $"Не удалось загрузить справочник SID: {ex.GetBaseException().Message}";
            _severity = Severity.Error;
        }
    }

    private async Task CreateAsync()
    {
        if (!_canManage || _saving)
            return;

        _name = _name.Trim();
        _comment = _comment.Trim();
        if (_name.Length == 0 || _name.Length > 64)
        {
            _message = "Название SID должно содержать от 1 до 64 символов.";
            _severity = Severity.Warning;
            return;
        }
        if (_comment.Length == 0)
        {
            _message = "Укажите комментарий.";
            _severity = Severity.Warning;
            return;
        }
        if (_comment.Length > 255)
        {
            _message = "Комментарий не должен превышать 255 символов.";
            _severity = Severity.Warning;
            return;
        }

        _saving = true;
        try
        {
            var created = await Repository.CreateListSidAsync(_name, _comment);
            _items = await Repository.GetListSidsAsync();
            _message = $"Создан SID: {created.PkListSid}";
            _severity = Severity.Success;
            MudDialog.Close(DialogResult.Ok(created.PkListSid));
        }
        catch (Exception ex)
        {
            _message = $"Не удалось создать SID: {ex.GetBaseException().Message}";
            _severity = Severity.Error;
        }
        finally
        {
            _saving = false;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
