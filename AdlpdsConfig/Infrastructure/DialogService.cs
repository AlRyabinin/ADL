using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using AdlpdsConfig.Utils;
using AdlpdsConfig.ViewModels;

namespace AdlpdsConfig.Infrastructure;

/// <summary>Реализация <see cref="IDialogService"/> для классического десктопного приложения.</summary>
internal sealed class DialogService : IDialogService
{
    /// <summary>Владелец нового диалога: активное окно, иначе главное.</summary>
    private static Window? Owner
    {
        get
        {
            if(Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
                return null;

            return desktop.Windows.LastOrDefault(w => w.IsActive && w.IsVisible)
                   ?? desktop.Windows.LastOrDefault(w => w.IsVisible)
                   ?? desktop.MainWindow;
        }
    }

    public Task MessageAsync(string text, string caption = "") =>
        ShowDialogAsync(new MessageViewModel(caption, text, yesNo: false));

    public async Task<bool> ConfirmAsync(string text, string caption = "") =>
        await ShowDialogAsync(new MessageViewModel(caption, text, yesNo: true));

    public async Task<string?> PromptAsync(string caption, string value)
    {
        var vm = new PromptViewModel(caption, value);
        return await ShowDialogAsync(vm) ? vm.Value : null;
    }

    public async Task<bool> ShowDialogAsync(WindowViewModelBase viewModel)
    {
        var window = ViewRegistry.Create(viewModel);
        var owner = Owner;

        if(owner == null)
        {
            window.Show();
            return false;
        }

        return await window.ShowDialog<bool>(owner);
    }

    public void Show(WindowViewModelBase viewModel)
    {
        var window = ViewRegistry.Create(viewModel);
        var owner = Owner;

        if(owner == null)
            window.Show();
        else
            window.Show(owner);
    }

    public async Task<bool> ShowLegacyAsync(Window window)
    {
        var owner = Owner;
        if(owner == null)
        {
            window.Show();
            return false;
        }

        return await window.ShowDialog<bool>(owner);
    }

    public void ShowLegacy(Window window)
    {
        var owner = Owner;
        if(owner == null)
            window.Show();
        else
            window.Show(owner);
    }

    public Task<IStorageFile?> OpenFileAsync(string title, params FilePickerFileType[] types) =>
        Owner is { } o ? FileDialogs.OpenFile(o, title, types) : Task.FromResult<IStorageFile?>(null);

    public Task<IReadOnlyList<IStorageFile>> OpenFilesAsync(string title, params FilePickerFileType[] types) =>
        Owner is { } o
            ? FileDialogs.OpenFiles(o, title, true, types)
            : Task.FromResult<IReadOnlyList<IStorageFile>>(Array.Empty<IStorageFile>());

    public Task<IStorageFile?> SaveFileAsync(string title, string suggestedName, string? defaultExtension,
        params FilePickerFileType[] types) =>
        Owner is { } o
            ? FileDialogs.SaveFile(o, title, suggestedName, defaultExtension, types)
            : Task.FromResult<IStorageFile?>(null);
}
