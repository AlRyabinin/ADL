using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.ViewModels;

/// <summary>Ввод названия группы устройств.</summary>
public sealed partial class GroupNameDialogViewModel : InputDialogViewModelBase
{
    [ObservableProperty]
    private string _name;

    public GroupNameDialogViewModel(IDialogService dialogs, string initial = "") : base(dialogs) =>
        _name = initial ?? "";

    public override string Title => "Название группы";

    protected override string ErrorCaption => "Проверка";

    /// <summary>Название без пробелов по краям.</summary>
    public string GroupName => (Name ?? "").Trim();

    protected override string? Validate() =>
        GroupName.Length == 0 ? "Название не может быть пустым." : null;
}
