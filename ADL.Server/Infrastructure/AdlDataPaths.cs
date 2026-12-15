using System;
using System.IO;

namespace ADL.Server.Infrastructure;

/// <summary>
/// Определяет постоянные каталоги ADL Server и переносит файлы
/// из прежней структуры хранения при первом запуске.
/// </summary>
public sealed class AdlDataPaths
{
    /// <summary>
    /// Имя переменной окружения для переопределения корневого каталога данных.
    /// </summary>
    public const string DataPathEnvironmentVariable = "ADL_DATA_PATH";

    /// <summary>
    /// Корневой каталог постоянных данных ADL Server.
    /// </summary>
    public string RootDirectory { get; }

    /// <summary>
    /// Каталог внешних настроек приложения.
    /// </summary>
    public string ConfigurationDirectory { get; }

    /// <summary>
    /// Каталог локальной базы данных SQLite.
    /// </summary>
    public string DatabaseDirectory { get; }

    /// <summary>
    /// Каталог настроек сетевого взаимодействия ADL.
    /// </summary>
    public string NetworkDirectory { get; }

    /// <summary>
    /// Каталог файлов журналов.
    /// </summary>
    public string LogsDirectory { get; }

    /// <summary>
    /// Каталог резервных копий.
    /// </summary>
    public string BackupsDirectory { get; }

    /// <summary>
    /// Полный путь к файлу настроек подключения к БД.
    /// </summary>
    public string DatabaseSettingsFilePath { get; }

    /// <summary>
    /// Полный путь к файлу сетевых настроек ADL.
    /// </summary>
    public string NetworkSettingsFilePath { get; }

    /// <summary>
    /// Полный путь к локальному файлу SQLite по умолчанию.
    /// </summary>
    public string SqliteDatabaseFilePath { get; }

    private AdlDataPaths(string rootDirectory, string contentRootDirectory)
    {
        RootDirectory = Path.GetFullPath(rootDirectory);
        ConfigurationDirectory = Path.Combine(RootDirectory, "Configuration");
        DatabaseDirectory = Path.Combine(RootDirectory, "Database");
        NetworkDirectory = Path.Combine(RootDirectory, "Network");
        LogsDirectory = Path.Combine(RootDirectory, "Logs");
        BackupsDirectory = Path.Combine(RootDirectory, "Backups");

        DatabaseSettingsFilePath = Path.Combine(
            ConfigurationDirectory,
            "database-settings.json");

        NetworkSettingsFilePath = Path.Combine(
            NetworkDirectory,
            "networksettings.json");

        SqliteDatabaseFilePath = Path.Combine(
            DatabaseDirectory,
            "adl.db");

        CreateDirectories();
        MigrateLegacyFiles(contentRootDirectory);
    }

    /// <summary>
    /// Преобразует путь к файлу данных в абсолютный путь.
    /// Относительные пути отсчитываются от корневого каталога данных ADL.
    /// </summary>
    /// <param name="path">Абсолютный или относительный путь.</param>
    /// <returns>Абсолютный путь к файлу.</returns>
    public string ResolvePath(string path)
    {
        if(string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Путь к файлу не задан.", nameof(path));

        if(string.Equals(path, ":memory:", StringComparison.OrdinalIgnoreCase))
            return path;

        return Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(RootDirectory, path));
    }

    /// <summary>
    /// Создаёт экземпляр путей с учётом операционной системы и окружения.
    /// Переменная ADL_DATA_PATH имеет приоритет над стандартным расположением.
    /// </summary>
    /// <param name="contentRootDirectory">Каталог приложения.</param>
    /// <param name="environmentName">Имя окружения ASP.NET Core.</param>
    public static AdlDataPaths Create(
        string contentRootDirectory,
        string environmentName)
    {
        var configuredPath = Environment.GetEnvironmentVariable(
            DataPathEnvironmentVariable);

        string rootDirectory;

        if(!string.IsNullOrWhiteSpace(configuredPath))
        {
            rootDirectory = Environment.ExpandEnvironmentVariables(
                configuredPath.Trim());
        }
        else if(string.Equals(
                    environmentName,
                    "Development",
                    StringComparison.OrdinalIgnoreCase))
        {
            // В режиме разработки данные остаются рядом с исходным проектом.
            rootDirectory = Path.Combine(contentRootDirectory, "data");
        }
        else if(OperatingSystem.IsWindows())
        {
            rootDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "ADL");
        }
        else
        {
            rootDirectory = "/var/lib/adl";
        }

        return new AdlDataPaths(rootDirectory, contentRootDirectory);
    }

    /// <summary>
    /// Создаёт все постоянные каталоги ADL Server.
    /// </summary>
    private void CreateDirectories()
    {
        Directory.CreateDirectory(ConfigurationDirectory);
        Directory.CreateDirectory(DatabaseDirectory);
        Directory.CreateDirectory(NetworkDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(BackupsDirectory);
    }

    /// <summary>
    /// Копирует существующие пользовательские файлы из старых расположений,
    /// если в новом каталоге соответствующие файлы ещё отсутствуют.
    /// Исходные файлы не удаляются.
    /// </summary>
    private void MigrateLegacyFiles(string contentRootDirectory)
    {
        CopyFirstExistingFile(
            DatabaseSettingsFilePath,
            Path.Combine(contentRootDirectory, "database-settings.json"),
            Path.Combine(contentRootDirectory, "Configuration", "database-settings.json"));

        CopyFirstExistingFile(
            NetworkSettingsFilePath,
            Path.Combine(contentRootDirectory, "data", "networksettings.json"),
            Path.Combine(contentRootDirectory, "Data", "networksettings.json"),
            Path.Combine(contentRootDirectory, "networksettings.json"));

        CopyFirstNonEmptyFile(
            SqliteDatabaseFilePath,
            Path.Combine(contentRootDirectory, "data", "adl.db"),
            Path.Combine(contentRootDirectory, "Data", "adl.db"));
    }

    /// <summary>
    /// Копирует первый найденный файл, если целевой файл ещё не существует.
    /// </summary>
    private static void CopyFirstExistingFile(
        string destinationPath,
        params string[] sourcePaths)
    {
        if(File.Exists(destinationPath))
            return;

        foreach(var sourcePath in sourcePaths)
        {
            if(!File.Exists(sourcePath) || PathsEqual(sourcePath, destinationPath))
                continue;

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.Copy(sourcePath, destinationPath, overwrite: false);
            return;
        }
    }

    /// <summary>
    /// Копирует первый найденный непустой файл, если целевой файл ещё не существует.
    /// </summary>
    private static void CopyFirstNonEmptyFile(
        string destinationPath,
        params string[] sourcePaths)
    {
        if(File.Exists(destinationPath))
            return;

        foreach(var sourcePath in sourcePaths)
        {
            if(!File.Exists(sourcePath) ||
               PathsEqual(sourcePath, destinationPath) ||
               new FileInfo(sourcePath).Length == 0)
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.Copy(sourcePath, destinationPath, overwrite: false);
            return;
        }
    }

    /// <summary>
    /// Сравнивает полные пути с учётом правил регистра текущей ОС.
    /// </summary>
    private static bool PathsEqual(string firstPath, string secondPath)
    {
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        return string.Equals(
            Path.GetFullPath(firstPath),
            Path.GetFullPath(secondPath),
            comparison);
    }
}
