using Avalonia.Controls;
using AdlpdsConfig.Controls.Devices;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;

namespace AdlpdsConfig.Controls;

// Часть окна fConfSaver: выбор SID и UUID из справочников БД.
public sealed partial class fConfSaver
{
    // ------------------------------------------------------------------
    // SID (справочник listSID), по аналогии с EditPuParametersForm
    // ------------------------------------------------------------------

    private sealed class SidComboItem
    {
        public string? Key { get; set; }
        public string Caption { get; set; } = "";
        public override string ToString() => Caption;
    }

    private string? SelectedSid => (cbSid.SelectedItem as SidComboItem)?.Key?.Trim();

    private async Task LoadSidsAsync(string? selectKey)
    {
        if(_repo == null)
            return;

        try
        {
            var records = await _repo.GetListSidsAsync();

            if(_closed)
                return;

            BindSids(records, selectKey);
        }
        catch(Exception ex)
        {
            if(_closed)
                return;

            await Dialogs.Message(this,
                "Не удалось загрузить список SID:\r\n" + ex.GetBaseException().Message,
                Title ?? "");
        }
    }

    private void BindSids(IReadOnlyList<ListSidEntity> records, string? selectedKey)
    {
        var items = new List<SidComboItem>
        {
            new() { Key = null, Caption = "— Не назначен —" }
        };

        items.AddRange(records.Select(x => new SidComboItem
        {
            Key = x.PkListSid?.Trim(),
            Caption = $"{x.NameObjSid} ({x.PkListSid?.Trim()})"
        }));

        cbSid.ItemsSource = items;

        int index = items.FindIndex(x =>
            string.Equals(x.Key, selectedKey?.Trim(), StringComparison.OrdinalIgnoreCase));

        cbSid.SelectedIndex = index >= 0 ? index : 0;
    }

    private async Task ManageSidAsync()
    {
        if(_repo == null)
            return;

        var form = new ListSidManagerForm(_repo);
        await form.ShowDialog(this);

        await LoadSidsAsync(form.CreatedPkListSid ?? SelectedSid ?? InitialPkListSid);
    }

    // ------------------------------------------------------------------
    // UUID (справочник listUUID для выбранного SID и типа устройства)
    // ------------------------------------------------------------------

    private sealed class UuidComboItem
    {
        public string? Key { get; set; }
        public string Caption { get; set; } = "";
        public override string ToString() => Caption;
    }

    private int _uuidLoadVersion;

    private string? SelectedUuid => (cbUuid.SelectedItem as UuidComboItem)?.Key?.Trim();

    /// <summary>ConfigType БД для типа подключённого устройства; null, если тип не поддержан.</summary>
    private string? ConfigTypeOrNull()
    {
        try
        {
            return DeviceConfigRepository.GetConfigTypeFromDeviceName(CurrentDevice.Name ?? "");
        }
        catch(NotSupportedException)
        {
            return null;
        }
    }

    private void SidSelectionChanged()
    {
        if(UuidSupported)
            _ = LoadUuidsAsync(SelectedUuid ?? InitialPkListUuid);
    }

    private async Task LoadUuidsAsync(string? selectKey)
    {
        if(_repo == null || !_repo.SupportsListUuid)
            return;

        int version = ++_uuidLoadVersion;
        string? sid = SelectedSid;
        string? type = ConfigTypeOrNull();
        var records = new List<ListUuidEntity>();

        if(!string.IsNullOrEmpty(sid) && type != null)
        {
            try
            {
                records = await _repo.GetListUuidsAsync(sid, type);
            }
            catch(Exception ex)
            {
                if(!_closed && version == _uuidLoadVersion)
                    await Dialogs.Message(this,
                        "Не удалось загрузить список UUID:\r\n" + ex.GetBaseException().Message,
                        Title ?? "");
            }
        }

        if(_closed || version != _uuidLoadVersion)
            return;

        BindUuids(records, selectKey);
    }

    private void BindUuids(IReadOnlyList<ListUuidEntity> records, string? selectedKey)
    {
        var items = new List<UuidComboItem>
        {
            new() { Key = null, Caption = "— Не выбран —" }
        };

        items.AddRange(records.Select(x => new UuidComboItem
        {
            Key = x.PkListUuid?.Trim(),
            Caption = $"{x.PkListUuid?.Trim()}"
        }));

        cbUuid.ItemsSource = items;

        int index = items.FindIndex(x =>
            string.Equals(x.Key, selectedKey?.Trim(), StringComparison.OrdinalIgnoreCase));

        cbUuid.SelectedIndex = index >= 0 ? index : 0;
    }

    private async Task ManageUuidAsync()
    {
        if(_repo == null)
            return;

        string? sid = SelectedSid;
        if(string.IsNullOrEmpty(sid))
        {
            await Dialogs.Message(this, "Сначала выберите SID.", Title ?? "");
            return;
        }

        string? type = ConfigTypeOrNull();
        if(type == null)
        {
            await Dialogs.Message(this, $"Тип устройства «{CurrentDevice.Name}» не поддерживается.", Title ?? "");
            return;
        }

        string caption = (cbSid.SelectedItem as SidComboItem)?.Caption ?? sid;
        var form = new ListUuidManagerForm(_repo, sid, type, caption);
        await form.ShowDialog(this);

        await LoadUuidsAsync(form.CreatedPkListUuid ?? SelectedUuid);
    }
}
