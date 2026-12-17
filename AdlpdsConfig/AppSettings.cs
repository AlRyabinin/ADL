using System.Text;

namespace AdlpdsConfig;

/// <summary>
/// Настройки приложения, хранящиеся в config.yaml: рядом с программой, если файл там уже есть,
/// иначе в каталоге конфигурации пользователя (~/.config/AdlpdsConfig в Linux).
/// </summary>
internal static class AppSettings
{
    private static string LocalPath => Path.Combine(AppContext.BaseDirectory, "config.yaml");

    private static string UserPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AdlpdsConfig", "config.yaml");

    public static string FilePath =>
        OperatingSystem.IsWindows() || File.Exists(LocalPath) ? LocalPath : UserPath;

    /// <summary>Путь к активной базе конфигураций</summary>
    public static string ActiveConfigDb { get; set; } = "";

    public static void Load()
    {
        ActiveConfigDb = "";
        try
        {
            if(!File.Exists(FilePath))
                return;

            foreach(var raw in File.ReadAllLines(FilePath))
            {
                var line = raw.Trim();
                if(line.Length == 0 || line.StartsWith("#"))
                    continue;
                int idx = line.IndexOf(':');
                if(idx <= 0)
                    continue;
                var key = line[..idx].Trim().Trim('"');
                var value = line[(idx + 1)..].Trim().Trim('"');
                if(key.Equals("config_db", StringComparison.OrdinalIgnoreCase))
                    ActiveConfigDb = value;
            }
        }
        catch
        {
        }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, $"config_db: {ActiveConfigDb}\n", Encoding.UTF8);
        }
        catch
        {
        }
    }
}
