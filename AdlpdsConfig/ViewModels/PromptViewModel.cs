using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>Окно ввода одной строки.</summary>
public sealed partial class PromptViewModel : WindowViewModelBase
{
    private readonly string _caption;

    [ObservableProperty]
    private string _value;

    public PromptViewModel(string caption, string value)
    {
        _caption = caption;
        _value = value;
    }

    public override string Title => _caption;

    [RelayCommand]
    private void Ok() => Close(true);

    [RelayCommand]
    private void Cancel() => Close(false);
}
