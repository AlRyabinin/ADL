using AdlpdsConfig.Infrastructure;
using AdlpdsConfig.ViewModels;

namespace AdlpdsConfig.Views;

public partial class NetSelectWindow : ViewWindow
{
    public NetSelectWindow()
    {
        InitializeComponent();

        // Двойной щелчок по строке равносилен кнопке OK (чисто визуальное поведение).
        InterfacesGrid.DoubleTapped += (_, _) =>
        {
            if(DataContext is NetSelectViewModel { SelectedRow: not null } vm)
                vm.OkCommand.Execute(null);
        };
    }
}
