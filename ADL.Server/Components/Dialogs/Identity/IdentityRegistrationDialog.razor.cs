using Microsoft.AspNetCore.Components;
using MudBlazor;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ADL.Server.Components.Dialogs.Identity;

/// <summary>Результат регистрации идентификаторов устройства в listSID/listUUID.</summary>
public sealed record IdentityRegistrationResult(
    string Sid,
    string? Uuid,
    string SidName,
    string Sn,
    string Comment);

/// <summary>
/// Диалог добавления SID и UUID, которых ещё нет в справочниках.
/// Алгоритмы генерации перенесены из fDeviceIdentityDialog.
/// </summary>
public partial class IdentityRegistrationDialog
{
    private static readonly Regex SidRegex = new("^[0-9A-F]{8}$", RegexOptions.Compiled);
    private static readonly Regex SnRegex = new("^SN :\\d{3}-\\d{4}-\\d{6}$", RegexOptions.Compiled);

    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter] public string DeviceCaption { get; set; } = string.Empty;
    [Parameter] public string Sid { get; set; } = string.Empty;
    [Parameter] public bool SidInDb { get; set; }
    [Parameter] public string Uuid { get; set; } = string.Empty;
    [Parameter] public bool UuidInDb { get; set; }
    [Parameter] public bool UuidUsable { get; set; }
    [Parameter] public int DeviceTypeId { get; set; }
    [Parameter] public string Note { get; set; } = string.Empty;
    [Parameter] public bool CanCreateSid { get; set; }
    [Parameter] public bool CanCreateUuid { get; set; }

    private string _sid = string.Empty;
    private string _sidName = string.Empty;
    private string _comment = string.Empty;
    private string _sn = string.Empty;
    private string _uuid = string.Empty;
    private string? _error;

    protected override void OnInitialized()
    {
        _sid = (Sid ?? string.Empty).Trim().ToUpperInvariant();
        _sidName = _sid.Length > 0 ? $"SID {_sid}" : string.Empty;
        _comment = $"Добавлено с устройства {DeviceCaption}";
        _uuid = (Uuid ?? string.Empty).Trim().ToUpperInvariant();
    }

    /// <summary>Генерирует 8-значный SID по алгоритму WinForms: 1 байт MD5 + 3 случайных байта.</summary>
    private void GenerateSid()
    {
        if (!CanCreateSid || SidInDb)
            return;

        string randomSid = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
        string md5Sid = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(randomSid)))[..2];
        _sid = md5Sid + randomSid;
        _sidName = $"SID {_sid}";
        _error = null;
    }

    /// <summary>Генерирует UUID v8 по SHA-256 от SN и идентификатора типа устройства.</summary>
    private void GenerateUuid()
    {
        if (!CanCreateUuid || UuidInDb || DeviceTypeId <= 0)
            return;

        if (!SnRegex.IsMatch(_sn.Trim()))
        {
            _error = "Введите SN в формате SN :091-0191-006910.";
            return;
        }

        string source = $"{_sn.Trim().ToUpperInvariant()}|{DeviceTypeId}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(source));
        byte[] uuidBytes = hash[..16];

        // Тот же вариант UUID версии 8, что используется в fDeviceIdentityDialog.
        uuidBytes[7] = (byte)((uuidBytes[7] & 0x0F) | 0x80);
        uuidBytes[8] = (byte)((uuidBytes[8] & 0x3F) | 0x80);

        _uuid = new Guid(uuidBytes).ToString("D").ToUpperInvariant();
        _error = null;
    }

    private void Confirm()
    {
        _sid = _sid.Trim().ToUpperInvariant();
        _uuid = _uuid.Trim().ToUpperInvariant();
        _sn = _sn.Trim();
        _sidName = _sidName.Trim();
        _comment = _comment.Trim();

        if (!SidInDb)
        {
            if (!CanCreateSid)
            {
                _error = "Недостаточно прав для создания SID.";
                return;
            }

            if (!SidRegex.IsMatch(_sid))
            {
                _error = "SID должен состоять из 8 шестнадцатеричных символов (0-9, A-F).";
                return;
            }

            if (_sidName.Length == 0 || _sidName.Length > 64)
            {
                _error = "Укажите название SID длиной от 1 до 64 символов.";
                return;
            }
        }

        bool addUuid = UuidUsable && !UuidInDb && _uuid.Length > 0;
        if (addUuid)
        {
            if (!CanCreateUuid)
            {
                _error = "Недостаточно прав для создания UUID.";
                return;
            }

            if (!Guid.TryParse(_uuid, out _))
            {
                _error = "UUID указан в неверном формате.";
                return;
            }

            if (!SnRegex.IsMatch(_sn))
            {
                _error = "Введите SN в формате SN :091-0191-006910.";
                return;
            }
        }

        if (SidInDb && !addUuid)
        {
            _error = "Нечего добавлять: укажите UUID.";
            return;
        }

        if (_comment.Length > 255)
            _comment = _comment[..255];

        MudDialog.Close(DialogResult.Ok(new IdentityRegistrationResult(
            _sid,
            addUuid ? _uuid : null,
            _sidName,
            _sn,
            _comment)));
    }

    private void Cancel() => MudDialog.Cancel();
}
