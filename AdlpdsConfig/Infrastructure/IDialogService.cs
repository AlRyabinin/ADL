using Avalonia.Platform.Storage;

namespace AdlpdsConfig.Infrastructure;

/// <summary>
/// Всё, что ViewModel делает с окнами: сообщения, вопросы, модальные диалоги и выбор файлов.
/// ViewModel работает только с этим интерфейсом и не создаёт окна сам.
/// </summary>
public interface IDialogService
{
    /// <summary>Сообщение с кнопкой OK.</summary>
    Task MessageAsync(string text, string caption = "");

    /// <summary>Вопрос «Да»/«Нет»; true — выбрано «Да».</summary>
    Task<bool> ConfirmAsync(string text, string caption = "");

    /// <summary>Ввод строки; null при отмене.</summary>
    Task<string?> PromptAsync(string caption, string value);

    /// <summary>Модальный диалог для ViewModel; true — закрыт через OK.</summary>
    Task<bool> ShowDialogAsync(WindowViewModelBase viewModel);

    /// <summary>Немодальное окно для ViewModel.</summary>
    void Show(WindowViewModelBase viewModel);

    /// <summary>
    /// ВРЕМЕННО: модальное показ ещё не перенесённого окна, собранного в коде.
    /// Удаляется, когда последняя форма переедет на AXAML + ViewModel.
    /// </summary>
    Task<bool> ShowLegacyAsync(Avalonia.Controls.Window window);

    /// <summary>ВРЕМЕННО: немодальный показ ещё не перенесённого окна.</summary>
    void ShowLegacy(Avalonia.Controls.Window window);

    Task<IStorageFile?> OpenFileAsync(string title, params FilePickerFileType[] types);

    Task<IReadOnlyList<IStorageFile>> OpenFilesAsync(string title, params FilePickerFileType[] types);

    Task<IStorageFile?> SaveFileAsync(string title, string suggestedName, string? defaultExtension,
        params FilePickerFileType[] types);
}
