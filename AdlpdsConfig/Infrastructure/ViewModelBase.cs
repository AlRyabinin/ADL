namespace AdlpdsConfig.Infrastructure;

/// <summary>
/// ViewModel окна, которая общается с пользователем через <see cref="IDialogService"/>.
/// Даёт безопасный запуск асинхронных действий: исключение показывается сообщением,
/// а не роняет приложение (замена async void-обёртки Safe из старого кода).
/// </summary>
public abstract class ViewModelBase : WindowViewModelBase
{
    protected ViewModelBase(IDialogService dialogs) => Dialogs = dialogs;

    protected IDialogService Dialogs { get; }

    /// <summary>Выполняет действие; необработанное исключение показывается в окне «Ошибка».</summary>
    protected async Task Safe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch(Exception ex)
        {
            await Dialogs.MessageAsync(ex.GetBaseException().Message, "Ошибка");
        }
    }

    protected Task Info(string text, string caption = "") => Dialogs.MessageAsync(text, caption);
}
