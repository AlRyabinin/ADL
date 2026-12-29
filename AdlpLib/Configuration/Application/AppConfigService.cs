using MySql.Data.MySqlClient;
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AdlpLib.Configuration.Application
{

    /// <summary>
    /// Сервис чтения/записи конфигурации приложения.
    /// Файл хранится в <c>%ProgramData%\MyCompany\MyApp\appsettings.json</c>.
    /// </summary>
    public static class AppConfigService
    {
        private const string CompanyFolder = "ADL";
        private const string AppFolder = "Adlp";

        /// <summary>
        /// Каталог, в котором хранится файл конфигурации.
        /// </summary>
        public static string ConfigDirectory { get; } = Path.Combine(
            // Windows: %ProgramData%. Linux/macOS: CommonApplicationData указывает на /usr/share,
            // куда обычный пользователь писать не может, поэтому используем каталог пользователя (~/.config).
            Environment.GetFolderPath(OperatingSystem.IsWindows()
                ? Environment.SpecialFolder.CommonApplicationData
                : Environment.SpecialFolder.ApplicationData),
            CompanyFolder, AppFolder);

        /// <summary>
        /// Полный путь к файлу конфигурации.
        /// </summary>
        public static string ConfigFilePath { get; } =
            Path.Combine(ConfigDirectory, "Configuration.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        /// <summary>
        /// Загружает конфигурацию из файла. Если файл отсутствует — возвращает конфигурацию по умолчанию
        /// (без записи на диск).
        /// </summary>
        /// <returns>Загруженная или созданная по умолчанию конфигурация.</returns>
        /// <exception cref="IOException">Ошибка чтения файла.</exception>
        /// <exception cref="JsonException">Файл содержит некорректный JSON.</exception>
        public static AppConfig Load()
        {
            Directory.CreateDirectory(ConfigDirectory);
            if(!File.Exists(ConfigFilePath)) return CreateDefault();

            var json = File.ReadAllText(ConfigFilePath);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? CreateDefault();
            return cfg;
        }

        /// <summary>
        /// Сохраняет конфигурацию на диск, создавая каталог при необходимости.
        /// </summary>
        /// <param name="config">Сохраняемая конфигурация.</param>
        /// <exception cref="UnauthorizedAccessException">Нет прав на запись в каталог конфигурации.</exception>
        public static void Save(AppConfig config)
        {
            Directory.CreateDirectory(ConfigDirectory);
            File.WriteAllText(ConfigFilePath, JsonSerializer.Serialize(config, JsonOptions));
        }

        /// <summary>
        /// Создаёт конфигурацию по умолчанию для MySQL.
        /// </summary>
        /// <returns>Новая конфигурация с предустановленными значениями.</returns>
        public static AppConfig CreateDefault() => new()
        {
            DatabaseType = DatabaseType.MySQL,
            MySql = new MySqlSettings
            {
                Server = "localhost",
                Port = 3306,
                Database = "adlp",
                User = "root",
                Password = ""
            }
        };

        /// <summary>
        /// Формирует строку подключения на основании конфигурации.
        /// </summary>
        /// <param name="cfg">Конфигурация приложения.</param>
        /// <returns>Готовая строка подключения для выбранного типа СУБД.</returns>
        /// <exception cref="NotSupportedException">Тип СУБД из конфигурации не поддержан.</exception>
        public static string BuildConnectionString(AppConfig cfg)
        {
            ArgumentNullException.ThrowIfNull(cfg);
            if(cfg.DatabaseType != DatabaseType.MySQL)
                throw new NotSupportedException($"Тип БД {cfg.DatabaseType} не поддержан.");

            return BuildMySqlConnectionString(cfg.MySql);
        }

        private static string BuildMySqlConnectionString(MySqlSettings s)
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = s.Server,
                Port = (uint)s.Port,
                Database = s.Database,
                UserID = s.User,
                Password = s.Password,
                AllowUserVariables = true,
                SslMode = MySqlSslMode.Preferred,
                AllowPublicKeyRetrieval = true
            };

            if(s.IntegratedSecurity)
            {
                builder.IntegratedSecurity = true;
            }

            return builder.ConnectionString;
        }
    }
}
