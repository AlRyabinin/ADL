using Avalonia.Controls;

namespace AdlpdsConfig.Infrastructure;

/// <summary>
/// Соответствие «ViewModel → окно». Заполняется один раз при старте (<see cref="App"/>),
/// сервис диалогов по нему создаёт нужное окно и назначает ему DataContext.
/// </summary>
internal static class ViewRegistry
{
    private static readonly Dictionary<Type, Func<Window>> Map = new();

    public static void Register<TViewModel, TWindow>()
        where TViewModel : WindowViewModelBase
        where TWindow : Window, new()
        => Map[typeof(TViewModel)] = () => new TWindow();

    public static Window Create(WindowViewModelBase viewModel)
    {
        if(!Map.TryGetValue(viewModel.GetType(), out var factory))
            throw new InvalidOperationException($"Для {viewModel.GetType().Name} не зарегистрировано окно.");

        var window = factory();
        window.DataContext = viewModel;
        return window;
    }
}
