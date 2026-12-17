using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls;

/// <summary>
/// Основа небольших модальных диалогов: сетка «подпись — поле», кнопки OK/Отмена.
/// Наследник добавляет поля через <see cref="AddText"/> и проверяет ввод в <see cref="ValidateAsync"/>.
/// OK закрывает окно с результатом true только после успешной проверки (как DialogResult.None в WinForms).
/// </summary>
public abstract class DialogWindow : Window
{
    private readonly Grid _fields = new() { RowSpacing = 8, ColumnSpacing = 10 };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
    private int _row;

    protected Button OkButton { get; } = new() { Content = "OK", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
    protected Button CancelButton { get; } = new() { Content = "Отмена", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };

    protected DialogWindow(string title, double width)
    {
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _fields.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        _fields.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        _buttons.Children.Add(OkButton);
        _buttons.Children.Add(CancelButton);

        var root = new StackPanel { Margin = new Thickness(16), Spacing = 14 };
        root.Children.Add(_fields);
        root.Children.Add(_buttons);
        Content = root;

        OkButton.Click += async (_, _) =>
        {
            if(await ValidateAsync())
                Close(true);
        };
        CancelButton.Click += (_, _) => Close(false);
    }

    /// <summary>Проверка введённых значений; false оставляет окно открытым.</summary>
    protected virtual Task<bool> ValidateAsync() => Task.FromResult(true);

    protected Task Warn(string text, string caption = "Ошибка") => Dialogs.Message(this, text, caption);

    protected TextBox AddText(string label, string text = "", int maxLength = 0)
    {
        var tb = new TextBox { Text = text };
        if(maxLength > 0)
            tb.MaxLength = maxLength;
        AddRow(label, tb);
        return tb;
    }

    protected TextBlock AddRow(string label, Control editor)
    {
        _fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(l, _row);
        Grid.SetRow(editor, _row);
        Grid.SetColumn(editor, 1);
        _fields.Children.Add(l);
        _fields.Children.Add(editor);
        _row++;
        return l;
    }

    /// <summary>Заголовок раздела (аналог GroupBox): строка на всю ширину.</summary>
    protected void AddHeading(string text)
    {
        _fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var t = new TextBlock { Text = text, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, _row == 0 ? 0 : 8, 0, 0) };
        Grid.SetRow(t, _row);
        Grid.SetColumnSpan(t, 2);
        _fields.Children.Add(t);
        _row++;
    }

    /// <summary>Добавляет произвольный элемент под полями (например, таблицу).</summary>
    protected void AddContent(Control control, int index = 1)
    {
        ((StackPanel)Content!).Children.Insert(index, control);
    }
}
