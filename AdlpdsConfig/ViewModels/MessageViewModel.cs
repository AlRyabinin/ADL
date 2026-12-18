using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>Сообщение (OK) или вопрос («Да»/«Нет»).</summary>
public sealed partial class MessageViewModel : WindowViewModelBase
{
    private readonly string _caption;

    public MessageViewModel(string caption, string text, bool yesNo)
    {
        _caption = caption;
        Text = text;
        YesNo = yesNo;
    }

    public override string Title => _caption;

    public string Text { get; }

    /// <summary>true — две кнопки «Да»/«Нет», иначе одна «OK».</summary>
    public bool YesNo { get; }

    public string OkText => YesNo ? "Да" : "OK";

    [RelayCommand]
    private void Ok() => Close(true);

    [RelayCommand]
    private void Cancel() => Close(false);
}
