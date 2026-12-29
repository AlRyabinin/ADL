using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using AdlpdsConfig.Infrastructure;
using AdlpdsConfig.Controls.DevicesGroup;
using AdlpdsConfig.ViewModels;
using AdlpdsConfig.Views;
using AdlpLib.Configuration.Application;

namespace AdlpdsConfig;

public sealed class App : Avalonia.Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        RegisterViews();
    }

    /// <summary>Соответствие ViewModel → окно; по нему <see cref="IDialogService"/> создаёт диалоги.</summary>
    private static void RegisterViews()
    {
        ViewRegistry.Register<MessageViewModel, MessageWindow>();
        ViewRegistry.Register<PromptViewModel, PromptWindow>();
        ViewRegistry.Register<NameDialogViewModel, NameDialogWindow>();
        ViewRegistry.Register<UuidDialogViewModel, UuidDialogWindow>();
        ViewRegistry.Register<MacDialogViewModel, MacDialogWindow>();
        ViewRegistry.Register<NetDialogViewModel, NetDialogWindow>();
        ViewRegistry.Register<GroupNameDialogViewModel, GroupNameDialogWindow>();
        ViewRegistry.Register<DevicesGroupViewModel, miDevicesGroup>();
        ViewRegistry.Register<NetSelectViewModel, NetSelectWindow>();
        ViewRegistry.Register<NetworkSettingsViewModel, NetworkSettingsWindow>();
        ViewRegistry.Register<BackupViewModel, BackupWindow>();
        ViewRegistry.Register<FirmwareViewModel, FirmwareWindow>();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Без сохранённой конфигурации БД показываем подсказку вместо главного окна
            // (в WinForms-версии это был MessageBox до Application.Run).
            desktop.MainWindow = File.Exists(AppConfigService.ConfigFilePath)
                ? new MainWindow { DataContext = new MainViewModel(AppServices.Dialogs) }
                : new ConfigMissingWindow { DataContext = new ConfigMissingViewModel() };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
