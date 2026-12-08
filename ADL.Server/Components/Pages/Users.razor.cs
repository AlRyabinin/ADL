using ADL.Server.Authorization;
using ADL.Server.Components.Dialogs;
using ADL.Server.Services;
using MudBlazor;
using System.Security.Claims;

namespace ADL.Server.Components.Pages
{
    public partial class Users
    {
        private List<UserDto> _users = new();

        private bool _loading;
        private string? _error;

        private uint _currentUserId;

        private bool _canOpenEditor;

        protected override async Task OnInitializedAsync()
        {
            var authState =
                await AuthenticationStateProvider.GetAuthenticationStateAsync();

            var id = authState.User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            uint.TryParse(id, out _currentUserId);

            var canEdit = await PermissionGate.IsAllowedAsync(AdlPermissions.UsersEdit);

            var canResetPassword = await PermissionGate.IsAllowedAsync(
                AdlPermissions.UsersPasswordReset);

            var canManagePermissions = await PermissionGate.IsAllowedAsync(
                AdlPermissions.PermissionsManage);

            _canOpenEditor = canEdit || canResetPassword || canManagePermissions;

            await LoadUsers();
        }

        /// <summary>
        /// Загрузка пользователей из БД.
        /// </summary>
        private async Task LoadUsers()
        {
            _loading = true;
            _error = null;

            try
            {
                _users = (await UserService.GetAllAsync()).ToList();
            }
            catch(Exception ex)
            {
                _error = ex.GetBaseException().Message;
            }
            finally
            {
                _loading = false;
            }
        }

        /// <summary>
        /// Открытие диалога создания или редактирования.
        /// </summary>
        /// <summary>
        /// Открытие диалога создания или редактирования пользователя.
        /// </summary>
        private async Task OpenEditor(UserDto? user)
        {
            if(user == null)
            {
                if(!await PermissionGate.IsAllowedAsync(
                        AdlPermissions.UsersCreate))
                {
                    Snackbar.Add(
                        "Недостаточно прав для создания пользователя.",
                        Severity.Error);

                    return;
                }
            }
            else
            {
                var canEdit = await PermissionGate.IsAllowedAsync(
                    AdlPermissions.UsersEdit);

                var canManagePermissions = await PermissionGate.IsAllowedAsync(
                    AdlPermissions.PermissionsManage);

                var canResetPassword = await PermissionGate.IsAllowedAsync(
                    AdlPermissions.UsersPasswordReset);

                if(!canEdit && !canManagePermissions && !canResetPassword)
                {
                    Snackbar.Add(
                        "Недостаточно прав для изменения пользователя.",
                        Severity.Error);

                    return;
                }
            }

            var parameters = new DialogParameters
            {
                [nameof(UserEditDialog.User)] = user
            };

            var options = new DialogOptions
            {
                FullWidth = true,
                MaxWidth = MaxWidth.Large,
                CloseOnEscapeKey = true,
                BackdropClick = false
            };

            var dialog = await DialogService.ShowAsync<UserEditDialog>(
                user == null
                    ? "Создание пользователя"
                    : $"Редактирование пользователя: {user.Login}",
                parameters,
                options);

            var result = await dialog.Result;

            if(result is { Canceled: false })
            {
                await LoadUsers();

                Snackbar.Add(
                    user == null
                        ? "Пользователь создан."
                        : "Данные пользователя сохранены.",
                    Severity.Success);
            }

            StateHasChanged();
        }

        /// <summary>
        /// Удаление пользователя.
        /// </summary>
        private async Task DeleteUser(UserDto user)
        {
            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.UsersDelete))
            {
                Snackbar.Add(
                    "Недостаточно прав для удаления пользователей.",
                    Severity.Error);

                return;
            }

            // Запрещаем удалять собственную учётную запись.
            if(user.Id == _currentUserId)
            {
                Snackbar.Add(
                    "Нельзя удалить текущую учётную запись.",
                    Severity.Warning);

                return;
            }

            var confirmed = await DialogService.ShowMessageBox("Удаление пользователя", $"Удалить пользователя «{user.Login}» ({user.FIO})?",
                yesText: "Удалить",
                cancelText: "Отмена",
                options: new DialogOptions
                {
                    CloseOnEscapeKey = true
                });

            if(confirmed != true)
                return;

            try
            {
                var deleted = await UserService.DeleteAsync(user.Id);

                if(!deleted)
                {
                    Snackbar.Add(
                        "Пользователь не найден.",
                        Severity.Warning);

                    return;
                }

                await LoadUsers();

                Snackbar.Add(
                    $"Пользователь «{user.Login}» удалён.",
                    Severity.Success);
            }
            catch(Exception ex)
            {
                Snackbar.Add(
                    $"Ошибка удаления: {ex.GetBaseException().Message}",
                    Severity.Error);
            }
        }
    }
}
