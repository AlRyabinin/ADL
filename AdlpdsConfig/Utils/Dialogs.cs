using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AdlpdsConfig.Utils;

/// <summary>
/// Замена MessageBox.Show / CenteredMessageBox из WinForms. В Avalonia готового окна сообщений нет,
/// а центрирование относительно владельца обеспечивает WindowStartupLocation.CenterOwner
/// (Win32-хуки старой реализации больше не нужны).
/// </summary>
public static class Dialogs
{
    /// <summary>Окно с одной кнопкой OK.</summary>
    public static Task Message(Window? owner, string text, string caption = "") =>
        ShowCore(owner, caption, text, yesNo: false);

    /// <summary>Окно с кнопками «Да»/«Нет»; true — выбрано «Да».</summary>
    public static Task<bool> Confirm(Window? owner, string text, string caption = "") =>
        ShowCore(owner, caption, text, yesNo: true);

    /// <summary>Окно ввода строки (замена ShowPrompt из WinForms); null при отмене.</summary>
    public static async Task<string?> Prompt(Window owner, string caption, string value)
    {
        var tb = new TextBox { Text = value, MinWidth = 340 };
        var ok = new Button { Content = "OK", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        var cancel = new Button { Content = "Отмена", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var body = new StackPanel { Margin = new Thickness(16), Spacing = 16 };
        body.Children.Add(tb);
        body.Children.Add(buttons);

        var window = new Window
        {
            Title = caption,
            Content = body,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ok.Click += (_, _) => window.Close(true);
        cancel.Click += (_, _) => window.Close(false);
        window.Opened += (_, _) => { tb.Focus(); tb.SelectAll(); };

        return await window.ShowDialog<bool>(owner) ? tb.Text : null;
    }

    private static async Task<bool> ShowCore(Window? owner, string caption, string text, bool yesNo)
    {
        var ok = new Button
        {
            Content = yesNo ? "Да" : "OK",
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
        if(yesNo)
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
        body.Children.Add(new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 520 });
        body.Children.Add(buttons);

        var window = new Window
        {
            Title = caption,
            Content = body,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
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
