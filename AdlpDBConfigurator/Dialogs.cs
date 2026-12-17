using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AdlpDBConfigurator;

/// <summary>Замена MessageBox.Show из WinForms: в Avalonia готового окна сообщений нет.</summary>
public static class Dialogs
{
    public static Task MessageAsync(Window? owner, string? title, string message) =>
        ShowAsync(owner, title, message, confirm: false);

    public static Task<bool> ConfirmAsync(Window? owner, string? title, string message) =>
        ShowAsync(owner, title, message, confirm: true);

    private static async Task<bool> ShowAsync(Window? owner, string? title, string message, bool confirm)
    {
        var ok = new Button
        {
            Content = confirm ? "Да" : "OK",
            MinWidth = 90,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = true
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        buttons.Children.Add(ok);

        Button? no = null;
        if(confirm)
        {
            no = new Button
            {
                Content = "Нет",
                MinWidth = 90,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsCancel = true
            };
            buttons.Children.Add(no);
        }

        var body = new StackPanel { Margin = new Thickness(16), Spacing = 16 };
        body.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 480
        });
        body.Children.Add(buttons);

        var window = new Window
        {
            Title = title ?? string.Empty,
            Content = body,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = owner != null
                ? WindowStartupLocation.CenterOwner
                : WindowStartupLocation.CenterScreen
        };

        ok.Click += (_, _) => window.Close(true);
        if(no != null)
            no.Click += (_, _) => window.Close(false);

        if(owner == null)
        {
            window.Show();
            return false;
        }

        return await window.ShowDialog<bool>(owner);
    }
}
