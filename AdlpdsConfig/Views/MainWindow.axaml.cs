using Avalonia.Controls;
using Avalonia.VisualTree;
using AdlpdsConfig.Infrastructure;
using AdlpdsConfig.ViewModels;

namespace AdlpdsConfig.Views;

public partial class MainWindow : ViewWindow
{
    public MainWindow()
    {
        InitializeComponent();

        // Двойной щелчок по строке открывает редактор. Вся логика — в команде ViewModel,
        // здесь только отличие «щелчок по строке» от «щелчка по заголовку/пустому месту».
        DevicesGrid.DoubleTapped += (_, e) =>
        {
            if(e.Source is Avalonia.Visual v &&
               v.GetSelfAndVisualAncestors().OfType<DataGridRow>().Any() &&
               DataContext is MainViewModel vm)
            {
                vm.OpenEditorCommand.Execute(null);
            }
        };
    }
}
