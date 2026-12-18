using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AdlpdsConfig.Pages.Main;

/// <summary>
/// Состояние главной страницы конфигуратора.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private DeviceListRow? _selectedDevice;
    private string _databasePath = "База не выбрана";
    private string _deviceCountText = "Devices: 0";

    /// <summary>Строки обнаруженных устройств.</summary>
    public ObservableCollection<DeviceListRow> Devices { get; } = new();

    /// <summary>Выбранное устройство.</summary>
    public DeviceListRow? SelectedDevice
    {
        get => _selectedDevice;
        set => SetField(ref _selectedDevice, value);
    }

    /// <summary>Путь к активной базе конфигураций.</summary>
    public string DatabasePath
    {
        get => _databasePath;
        set => SetField(ref _databasePath, value);
    }

    /// <summary>Текст со счётчиком обнаруженных устройств.</summary>
    public string DeviceCountText
    {
        get => _deviceCountText;
        set => SetField(ref _deviceCountText, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
