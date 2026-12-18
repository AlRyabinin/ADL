using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.Infrastructure;

/// <summary>
/// Основа ViewModel любого окна. Окно (<see cref="ViewWindow"/>) подписывается на
/// <see cref="CloseRequested"/>, вызывает <see cref="OnOpenedAsync"/> после показа и
/// <see cref="OnClosed"/> после закрытия, поэтому ViewModel не знает о типах Avalonia.
/// </summary>
public abstract class WindowViewModelBase : ObservableObject
{
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Запрос закрыть окно; параметр — результат диалога (true = OK).</summary>
    public event Action<bool>? CloseRequested;

    /// <summary>Окно закрыто: колбэки из сетевых потоков после этого игнорируются.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Токен, отменяемый при закрытии окна.</summary>
    protected CancellationToken Lifetime => _lifetime.Token;

    /// <summary>Заголовок окна.</summary>
    public virtual string Title => "";

    protected void Close(bool result = false) => CloseRequested?.Invoke(result);

    /// <summary>Вызывается окном после показа (замена Window.Opened).</summary>
    public virtual Task OnOpenedAsync() => Task.CompletedTask;

    /// <summary>Вызывается окном при закрытии (после этого IsClosed == true).</summary>
    public virtual void OnClosed()
    {
        IsClosed = true;
        _lifetime.Cancel();
    }

    /// <summary>
    /// Выполняет действие в UI-потоке; пропускает его, если окно уже закрыто.
    /// Нужен для колбэков, которые приходят из сетевого потока ядра.
    /// </summary>
    protected void PostToUi(Action action)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if(!IsClosed)
                action();
        });
    }
}
