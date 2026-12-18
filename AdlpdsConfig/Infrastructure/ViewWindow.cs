using Avalonia.Controls;

namespace AdlpdsConfig.Infrastructure;

/// <summary>
/// Базовое окно для AXAML-представлений. Связывает окно с <see cref="WindowViewModelBase"/>:
/// закрытие по запросу ViewModel, уведомления об открытии и закрытии.
/// Другой логики (кроме чисто визуальной) в наследниках быть не должно.
/// </summary>
public class ViewWindow : Window
{
    private WindowViewModelBase? _vm;
    private bool _opened;

    protected ViewWindow()
    {
        DataContextChanged += (_, _) => Attach();
        Opened += async (_, _) =>
        {
            _opened = true;
            if(_vm != null)
                await RunOpenedAsync(_vm);
        };
        Closed += (_, _) => _vm?.OnClosed();
    }

    private void Attach()
    {
        if(_vm != null)
            _vm.CloseRequested -= OnCloseRequested;

        _vm = DataContext as WindowViewModelBase;

        if(_vm == null)
            return;

        _vm.CloseRequested += OnCloseRequested;
        Title = _vm.Title;

        // DataContext назначили уже после показа окна (редкий случай).
        if(_opened)
            _ = RunOpenedAsync(_vm);
    }

    private void OnCloseRequested(bool result) => Close(result);

    private async Task RunOpenedAsync(WindowViewModelBase vm)
    {
        try
        {
            await vm.OnOpenedAsync();
        }
        catch(Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OnOpened] {ex}");
        }
    }
}
