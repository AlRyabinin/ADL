using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>
/// Основа небольших диалогов ввода: OK закрывает окно с результатом true только после
/// успешной проверки, иначе показывает сообщение и оставляет окно открытым.
/// </summary>
public abstract partial class InputDialogViewModelBase : ViewModelBase
{
    protected InputDialogViewModelBase(IDialogService dialogs) : base(dialogs)
    {
    }

    /// <summary>Подпись окна с сообщением об ошибке проверки.</summary>
    protected virtual string ErrorCaption => "Ошибка";

    /// <summary>Текст ошибки или null, если ввод корректен.</summary>
    protected abstract string? Validate();

    [RelayCommand]
    private async Task Ok()
    {
        string? error = Validate();
        if(error != null)
        {
            await Dialogs.MessageAsync(error, ErrorCaption);
            return;
        }

        Close(true);
    }

    [RelayCommand]
    private void Cancel() => Close(false);
}
