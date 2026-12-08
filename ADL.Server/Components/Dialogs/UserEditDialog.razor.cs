
using ADL.Server.Authorization;
using ADL.Server.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace ADL.Server.Components.Dialogs;

/// <summary>
/// Диалог создания и редактирования пользователей ADL.
/// </summary>
public partial class UserEditDialog
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter]
    public UserDto? User { get; set; }

    private bool CanCreate;
    private bool CanEditUser;
    private bool CanResetPassword;
    private bool CanManagePermissions;

    private bool CanSave =>
        IsEditing
            ? CanEditUser || CanResetPassword || CanManagePermissions
            : CanCreate;

    private string _login = "";
    private string _fio = "";
    private string _password = "";

    private bool _saving;
    private string? _error;

    private bool IsEditing => User != null;

    private HashSet<string> _selectedPermissions = new();

    private IEnumerable<IGrouping<string, AdlPermissionDefinition>>
        PermissionGroups =>
            AdlPermissions.All.GroupBy(x => x.Category);

    /// <summary>
    /// Получение разрешений текущего пользователя
    /// и заполнение данных редактируемого пользователя.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        CanCreate = await PermissionGate.IsAllowedAsync(
            AdlPermissions.UsersCreate);

        CanEditUser = await PermissionGate.IsAllowedAsync(
            AdlPermissions.UsersEdit);

        CanResetPassword = await PermissionGate.IsAllowedAsync(
            AdlPermissions.UsersPasswordReset);

        CanManagePermissions = await PermissionGate.IsAllowedAsync(
            AdlPermissions.PermissionsManage);

        if(User == null)
            return;

        _login = User.Login;
        _fio = User.FIO;

        _selectedPermissions = User.Permissions
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Изменение состояния разрешения.
    /// </summary>
    private void SetPermission(string code, bool selected)
    {
        if(!CanManagePermissions || _saving)
            return;

        if(selected)
            _selectedPermissions.Add(code);
        else
            _selectedPermissions.Remove(code);
    }

    /// <summary>
    /// Назначение всех доступных разрешений.
    /// </summary>
    private void SelectAll()
    {
        if(!CanManagePermissions)
            return;

        _selectedPermissions = AdlPermissions.All
            .Select(x => x.Code)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Снятие всех разрешений.
    /// </summary>
    private void ClearAll()
    {
        if(!CanManagePermissions)
            return;

        _selectedPermissions.Clear();
    }

    /// <summary>
    /// Сохранение пользователя с повторной проверкой разрешений.
    /// </summary>
    /// <summary>
    /// Сохранение пользователя вместе с разрешениями и паролем.
    /// </summary>
    private async Task Save()
    {
        if(_saving)
            return;

        _saving = true;
        _error = null;

        try
        {
            // Повторная проверка разрешений.
            CanCreate = await PermissionGate.IsAllowedAsync(
                AdlPermissions.UsersCreate);

            CanEditUser = await PermissionGate.IsAllowedAsync(
                AdlPermissions.UsersEdit);

            CanResetPassword = await PermissionGate.IsAllowedAsync(
                AdlPermissions.UsersPasswordReset);

            CanManagePermissions = await PermissionGate.IsAllowedAsync(
                AdlPermissions.PermissionsManage);

            if(!CanSave)
                throw new InvalidOperationException(
                    "Недостаточно прав для выполнения операции.");

            if(User == null)
            {
                // Создание пользователя вместе с правами.
                if(!CanCreate)
                    throw new InvalidOperationException(
                        "Недостаточно прав для создания пользователя.");

                if(string.IsNullOrWhiteSpace(_login) ||
                    string.IsNullOrWhiteSpace(_fio) ||
                    string.IsNullOrWhiteSpace(_password))
                {
                    throw new InvalidOperationException(
                        "Заполните логин, ФИО и пароль.");
                }

                await UserService.CreateAsync(
                    _login,
                    _password,
                    _fio,
                    CanManagePermissions
                        ? _selectedPermissions
                        : Array.Empty<string>());
            }
            else
            {
                var newPassword =
                    CanResetPassword &&
                    !string.IsNullOrWhiteSpace(_password)
                        ? _password
                        : null;

                if(!CanEditUser &&
                    !CanManagePermissions &&
                    newPassword == null)
                {
                    throw new InvalidOperationException(
                        "Нет изменений для сохранения.");
                }

                // Изменение всех разрешённых полей одной операцией.
                var updated = await UserService.UpdateAsync(
                    User.Id,

                    CanEditUser ? _login : null,

                    CanEditUser ? _fio : null,

                    CanManagePermissions
                        ? _selectedPermissions
                        : null,

                    newPassword);

                if(!updated)
                    throw new InvalidOperationException(
                        "Пользователь не найден.");
            }

            MudDialog.Close(DialogResult.Ok(true));
        }
        catch(Exception ex)
        {
            _error = ex.GetBaseException().Message;
        }
        finally
        {
            _saving = false;
        }
    }

    /// <summary>
    /// Закрытие диалога без сохранения.
    /// </summary>
    private void Cancel()
    {
        MudDialog.Cancel();
    }
}
