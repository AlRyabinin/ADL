using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace AdlpdsConfig.Utils;

/// <summary>
/// Обёртки над StorageProvider: замена OpenFileDialog / SaveFileDialog из WinForms.
/// Фильтры задаются как пары «название — маски».
/// </summary>
public static class FileDialogs
{
    public static FilePickerFileType Type(string name, params string[] patterns) =>
        new(name) { Patterns = patterns };

    public static readonly FilePickerFileType Json = Type("JSON", "*.json");
    public static readonly FilePickerFileType All = FilePickerFileTypes.All;

    public static async Task<IReadOnlyList<IStorageFile>> OpenFiles(
        Window owner, string title, bool multiple, params FilePickerFileType[] types)
    {
        return await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = multiple,
            FileTypeFilter = types.Length > 0 ? types : new[] { All }
        });
    }

    public static async Task<IStorageFile?> OpenFile(Window owner, string title, params FilePickerFileType[] types)
    {
        var files = await OpenFiles(owner, title, false, types);
        return files.Count > 0 ? files[0] : null;
    }

    public static Task<IStorageFile?> SaveFile(
        Window owner, string title, string suggestedName, string? defaultExtension, params FilePickerFileType[] types)
    {
        return owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = defaultExtension,
            FileTypeChoices = types.Length > 0 ? types : new[] { All }
        });
    }

    public static async Task<string> ReadAllText(IStorageFile file)
    {
        await using var stream = await file.OpenReadAsync();
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    public static async Task<byte[]> ReadAllBytes(IStorageFile file)
    {
        await using var stream = await file.OpenReadAsync();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return ms.ToArray();
    }

    public static async Task WriteAllText(IStorageFile file, string text)
    {
        await using var stream = await file.OpenWriteAsync();
        stream.SetLength(0);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(text);
    }

    /// <summary>Локальный путь файла или null (если выбор вернул не файловый URI).</summary>
    public static string? LocalPath(IStorageItem item) => item.TryGetLocalPath();
}
