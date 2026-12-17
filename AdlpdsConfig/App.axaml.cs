using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using AdlpLib.Configuration.Application;

namespace AdlpdsConfig;

public sealed class App : Avalonia.Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Без сохранённой конфигурации БД показываем подсказку вместо главного окна
            // (в WinForms-версии это был MessageBox до Application.Run).
            desktop.MainWindow = File.Exists(AppConfigService.ConfigFilePath)
                ? new fMain()
                : CreateConfigMissingWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Window CreateConfigMissingWindow()
    {
        var ok = new Button { Content = "OK", MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        var body = new StackPanel { Margin = new Thickness(16), Spacing = 16 };
        body.Children.Add(new TextBlock
        {
            Text = "Конфигурация не найдена.\n\n" +
                   "Запустите приложение-конфигуратор AdlpDBConfigurator, " +
                   "чтобы настроить подключение к базе данных, после чего запустите " +
                   "это приложение снова.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxWidth = 480
        });
        body.Children.Add(ok);

        var window = new Window
        {
            Title = "Требуется настройка",
            Content = body,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        ok.Click += (_, _) => window.Close();
        return window;
    }
}
