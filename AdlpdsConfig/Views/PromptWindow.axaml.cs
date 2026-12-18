using AdlpdsConfig.Infrastructure;

namespace AdlpdsConfig.Views;

public partial class PromptWindow : ViewWindow
{
    public PromptWindow()
    {
        InitializeComponent();

        // Чисто визуальное поведение: фокус и выделение текста при открытии.
        Opened += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }
}
