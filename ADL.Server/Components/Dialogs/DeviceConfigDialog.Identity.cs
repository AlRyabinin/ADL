using ADL.Server.Components.Dialogs.Identity;

namespace ADL.Server.Components.Dialogs;

/// <summary>
/// Состояние привязки конфигурации к справочникам SID и UUID.
/// </summary>
public partial class DeviceConfigDialog
{
    private string? _selectedPkListSid;
    private string? _selectedPkListUuid;

    /// <summary>
    /// Получает выбранные пользователем ключи справочников.
    /// </summary>
    private Task OnIdentitySelectionChanged(
        DeviceIdentitySelection selection)
    {
        _selectedPkListSid = selection.PkListSid;
        _selectedPkListUuid = selection.PkListUuid;

        return Task.CompletedTask;
    }

    /// <summary>
    /// Устанавливает ссылки из импортированной конфигурации.
    /// </summary>
    private void SetImportedIdentityReferences(
        string? pkListSid,
        string? pkListUuid)
    {
        _selectedPkListSid =
            string.IsNullOrWhiteSpace(pkListSid)
                ? null
                : pkListSid.Trim();

        _selectedPkListUuid =
            string.IsNullOrWhiteSpace(pkListUuid)
                ? null
                : pkListUuid.Trim();
    }
}