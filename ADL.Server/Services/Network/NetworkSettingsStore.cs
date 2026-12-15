
using System.Text.Json;
using ADL.Server.Infrastructure;

namespace Adl.Server.Services.Network;

/// <summary>
/// Загружает и сохраняет настройки сетевого интерфейса ADL.
/// </summary>
public sealed class NetworkSettingsStore
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    /// <summary>
    /// Создаёт хранилище настроек.
    /// </summary>
    public NetworkSettingsStore(AdlDataPaths dataPaths)
    {
        _filePath = dataPaths.NetworkSettingsFilePath;

        var directory = Path.GetDirectoryName(_filePath);
        if(!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);
    }

    /// <summary>
    /// Загружает настройки сетевого интерфейса.
    /// Если файл отсутствует, возвращает настройки по умолчанию.
    /// </summary>
    public async Task<NetworkSettings> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            if(!File.Exists(_filePath))
                return new NetworkSettings();

            await using var stream = File.OpenRead(_filePath);

            return await JsonSerializer.DeserializeAsync<NetworkSettings>(
                       stream,
                       JsonOptions,
                       cancellationToken)
                   ?? new NetworkSettings();
        }
        catch(JsonException)
        {
            return new NetworkSettings();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Сохраняет настройки сетевого интерфейса.
    /// </summary>
    public async Task SaveAsync(
        NetworkSettings settings,
        CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var temporaryPath = _filePath + ".tmp";

            await using(var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    settings,
                    JsonOptions,
                    cancellationToken);
            }

            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            _lock.Release();
        }
    }
}
