using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.ViewModels;

/// <summary>Ввод имени устройства.</summary>
public sealed partial class NameDialogViewModel : InputDialogViewModelBase
{
    [ObservableProperty]
    private string _name;

    public NameDialogViewModel(IDialogService dialogs, string currentName = "") : base(dialogs) =>
        _name = currentName;

    public override string Title => "Имя устройства";

    public int MaxLength => 32;

    public string DeviceName => (Name ?? "").Trim();

    protected override string? Validate() =>
        DeviceName.Length == 0 ? "Имя не может быть пустым." : null;
}
