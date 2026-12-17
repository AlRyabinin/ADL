using System.ComponentModel;
using ADLDeviceEmulator.Models;

namespace ADLDeviceEmulator;

/// <summary>
/// Строка таблицы главного окна: обёртка над <see cref="VirtualDeviceConfig"/> с уведомлениями
/// об изменениях и вычисляемым состоянием «Запущено/Остановлено» (в WinForms это делал CellFormatting).
/// </summary>
public sealed class DeviceRow : INotifyPropertyChanged
{
    private bool _isRunning;

    public DeviceRow(VirtualDeviceConfig config) => Config = config;

    public VirtualDeviceConfig Config { get; private set; }

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if(_isRunning == value) return;
            _isRunning = value;
            Raise(nameof(RuntimeStatus));
        }
    }

    public bool Enabled => Config.Enabled;
    public string Type => Config.Type;
    public string DeviceName => Config.DeviceName;
    public string Uuid => Config.Uuid.ToString();
    public int Block => Config.Block;
    public int Port => Config.Port;
    public string IpAddress => Config.IpAddress;
    public string Mac => Config.Mac;
    public string ChannelIndexes => Config.ChannelIndexes;
    public string OwnAddress => Config.OwnAddress;
    public string Subscriptions => Config.Subscriptions;
    public string RuntimeStatus => IsRunning ? "Запущено" : "Остановлено";

    public void Replace(VirtualDeviceConfig config)
    {
        Config = config;
        Refresh();
    }

    /// <summary>Сообщает таблице, что все значения строки могли измениться.</summary>
    public void Refresh() => Raise(string.Empty);

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
