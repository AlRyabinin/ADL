using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.ViewModels;

/// <summary>Ввод MAC-адреса устройства.</summary>
public sealed partial class MacDialogViewModel : InputDialogViewModelBase
{
    [ObservableProperty]
    private string _mac;

    public MacDialogViewModel(IDialogService dialogs, string currentMac = "") : base(dialogs) =>
        _mac = currentMac;

    public override string Title => "MAC-адрес";

    public string MacAddress => (Mac ?? "").Trim();

    protected override string? Validate()
    {
        var mac = MacAddress;
        bool valid = mac.Length == 17 &&
                     mac.Split(':').Length == 6 &&
                     mac.Replace(":", "").All("0123456789ABCDEFabcdef".Contains);

        return valid ? null : "Некорректный MAC-адрес. Используйте формат AA:BB:CC:DD:EE:FF";
    }
}
