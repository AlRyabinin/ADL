using System.ComponentModel;

namespace AdlpdsConfig.Pages.Main;

/// <summary>Строка списка обнаруженных устройств.</summary>
public sealed class DeviceListRow : INotifyPropertyChanged
{
    private string _type = "", _ip = "", _uuid = "", _preset = "", _backup = "";
    private int _block;

    /// <summary>Стабильный ключ устройства.</summary>
    public string Key { get; init; } = "";

    /// <summary>Тип устройства.</summary>
    public string Type { get => _type; set => Set(ref _type, value, nameof(Type)); }

    /// <summary>Номер блока.</summary>
    public int Block { get => _block; set { if (_block != value) { _block = value; Raise(nameof(Block)); } } }

    /// <summary>IP-адрес устройства.</summary>
    public string Ip { get => _ip; set => Set(ref _ip, value, nameof(Ip)); }

    /// <summary>UUID устройства.</summary>
    public string Uuid { get => _uuid; set => Set(ref _uuid, value, nameof(Uuid)); }

    /// <summary>Имя активного пресета.</summary>
    public string Preset { get => _preset; set => Set(ref _preset, value, nameof(Preset)); }

    /// <summary>Состояние поддержки резервного копирования.</summary>
    public string Backup { get => _backup; set => Set(ref _backup, value, nameof(Backup)); }

    private void Set(ref string field, string value, string name)
    {
        if (field == value) return;
        field = value;
        Raise(name);
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}
