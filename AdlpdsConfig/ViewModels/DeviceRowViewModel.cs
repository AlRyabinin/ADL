using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.ViewModels;

/// <summary>Строка списка обнаруженных устройств на главном окне.</summary>
public sealed partial class DeviceRowViewModel : ObservableObject
{
    /// <summary>Стабильный ключ устройства.</summary>
    public string Key { get; init; } = "";

    /// <summary>Тип устройства.</summary>
    [ObservableProperty] private string _type = "";

    /// <summary>Номер блока.</summary>
    [ObservableProperty] private int _block;

    /// <summary>IP-адрес устройства.</summary>
    [ObservableProperty] private string _ip = "";

    /// <summary>UUID устройства.</summary>
    [ObservableProperty] private string _uuid = "";

    /// <summary>Имя активного пресета.</summary>
    [ObservableProperty] private string _preset = "";

    /// <summary>Состояние поддержки резервного копирования.</summary>
    [ObservableProperty] private string _backup = "";
}
