using Microsoft.Extensions.Configuration;
using ADL.Server.Authorization;
using Microsoft.Data.Sqlite;
using MudBlazor;
using MySqlConnector;
using System.Text.Json;

namespace ADL.Server.Components.Pages
{
    public partial class Settings
    {
        private string _provider = "SQLite";

        private string _server = "127.0.0.1";
        private uint _port = 3306;
        private string _database = "";
        private string _user = "";
        private string _password = "";

        private string _sqlitePath = "";

        private bool _showPassword;
        private bool _testing;
        private bool _saving;

        private string _message = "";
        private Severity _messageSeverity = Severity.Info;

        protected override void OnInitialized()
        {
            _provider = Configuration["Database:Provider"] ?? "SQLite";

            if(string.Equals(_provider, "MySQL", StringComparison.OrdinalIgnoreCase))
            {
                var connectionString = Configuration.GetConnectionString("Adl");

                if(!string.IsNullOrWhiteSpace(connectionString))
                {
                    var csb = new MySqlConnectionStringBuilder(connectionString);

                    _server = csb.Server;
                    _port = csb.Port;
                    _database = csb.Database;
                    _user = csb.UserID;
                    _password = csb.Password;
                }
            }
            else
            {
                var connectionString = Configuration.GetConnectionString("Adl");
                _sqlitePath = DataPaths.SqliteDatabaseFilePath;

                if(!string.IsNullOrWhiteSpace(connectionString))
                {
                    var csb = new SqliteConnectionStringBuilder(connectionString);
                    _sqlitePath = csb.DataSource;
                }
            }
        }

        private async Task TestConnection()
        {
            _testing = true;
            _message = "";

            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.DatabaseSettingsManage))
            {
                _message = "Недостаточно прав для проверки подключения.";
                _messageSeverity = Severity.Error;
                return;
            }

            try
            {
                if(_provider == "MySQL")
                {
                    var csb = BuildMySqlConnectionString();

                    await using var connection = new MySqlConnection(csb.ConnectionString);
                    await connection.OpenAsync();
                }
                else
                {
                    var csb = BuildSqliteConnectionString();

                    await using var connection = new SqliteConnection(csb.ConnectionString);
                    await connection.OpenAsync();
                }

                _message = "Подключение к базе данных успешно установлено.";
                _messageSeverity = Severity.Success;
            }
            catch(Exception ex)
            {
                _message = $"Ошибка подключения: {ex.Message}";
                _messageSeverity = Severity.Error;
            }
            finally
            {
                _testing = false;
            }
        }

        private async Task SaveSettings()
        {
            _saving = true;
            _message = "";

            if(!await PermissionGate.IsAllowedAsync(AdlPermissions.DatabaseSettingsManage))
            {
                _message = "Недостаточно прав для изменения настроек БД.";
                _messageSeverity = Severity.Error;
                return;
            }

            try
            {
                string connectionString;

                if(_provider == "MySQL")
                {
                    connectionString = BuildMySqlConnectionString().ConnectionString;
                }
                else
                {
                    connectionString = BuildSqliteConnectionString().ConnectionString;
                }

                var settings = new
                {
                    Database = new
                    {
                        Provider = _provider,
                        ApplyMigrationsOnStartup = Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup")
                    },
                    ConnectionStrings = new
                    {
                        Adl = connectionString
                    }
                };

                var path = DataPaths.DatabaseSettingsFilePath;

                var json = JsonSerializer.Serialize(
                    settings,
                    new JsonSerializerOptions { WriteIndented = true });

                var temporaryPath = path + ".tmp";
                await File.WriteAllTextAsync(temporaryPath, json);
                File.Move(temporaryPath, path, overwrite: true);

                _message = "Настройки сохранены. Перезапустите ADL Server.";
                _messageSeverity = Severity.Success;
            }
            catch(Exception ex)
            {
                _message = $"Ошибка сохранения: {ex.Message}";
                _messageSeverity = Severity.Error;
            }
            finally
            {
                _saving = false;
            }
        }

        private MySqlConnectionStringBuilder BuildMySqlConnectionString()
        {
            return new MySqlConnectionStringBuilder
            {
                Server = _server,
                Port = _port,
                Database = _database,
                UserID = _user,
                Password = _password,
                GuidFormat = MySqlGuidFormat.None
            };
        }

        private SqliteConnectionStringBuilder BuildSqliteConnectionString()
        {
            var path = _sqlitePath.Trim();

            if(!Path.IsPathRooted(path))
                path = DataPaths.ResolvePath(path);

            var directory = Path.GetDirectoryName(path);

            if(!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            return new SqliteConnectionStringBuilder
            {
                DataSource = path,
                ForeignKeys = true
            };
        }
    }
}
