using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.ViewModels;

/// <summary>Ввод UUID устройства.</summary>
public sealed partial class UuidDialogViewModel : InputDialogViewModelBase
{
    [ObservableProperty]
    private string _uuid;

    public UuidDialogViewModel(IDialogService dialogs, string currentUuid = "") : base(dialogs) =>
        _uuid = currentUuid;

    public override string Title => "UUID устройства";

    public string DeviceUuid => (Uuid ?? "").Trim();

    protected override string? Validate() =>
        Guid.TryParse(DeviceUuid, out _) ? null : "Некорректный формат UUID.";
}
