using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using AdlpLib.Configuration.Application;

namespace AdlpDBConfigurator;

/// <summary>
/// Главное окно конфигуратора: выбор типа СУБД, ввод параметров подключения,
/// проверка подключения и сохранение конфигурации.
/// </summary>
public sealed partial class MainWindow : Window
{
    private AppConfig _config = new();

    public MainWindow()
    {
        InitializeComponent();
        if(Design.IsDesignMode)
            return;

        _dbTypeCombo.ItemsSource = Enum.GetValues<DatabaseType>();
        _dbTypeCombo.SelectionChanged += (_, _) => ApplyTypeVisibility();

        _openFolderText.Text = $"Папка конфигурации: {AppConfigService.ConfigDirectory}";
        _openFolderLink.Click += (_, _) => OpenConfigFolder();
        _browseBtn.Click += async (_, _) => await BrowseSqliteFileAsync();
        _testBtn.Click += (_, _) => TestConnection();
        _cancelBtn.Click += (_, _) => Close();
        _saveBtn.Click += async (_, _) => await SaveAsync();

        // Встроенная аутентификация MySQL по учётной записи ОС в Linux недоступна.
        // Значение из конфигурации сохраняется как есть — прячем только флажок.
        _integratedSecurityCheck.IsVisible = OperatingSystem.IsWindows();

        LoadConfig();
    }

    /// <summary>Загружает конфигурацию с диска и переносит её значения в элементы управления.</summary>
    private void LoadConfig()
    {
        _config = AppConfigService.Load();

        _dbTypeCombo.SelectedItem = _config.DatabaseType;
        if(_dbTypeCombo.SelectedIndex < 0)
            _dbTypeCombo.SelectedIndex = 0;

        // SQLite
        _sqlitePathBox.Text = _config.Sqlite.DatabasePath;

        // MySQL
        _serverBox.Text = _config.MySql.Server;
        _portBox.Value = _config.MySql.Port;
        _databaseBox.Text = _config.MySql.Database;
        _userBox.Text = _config.MySql.User;
        _passwordBox.Text = _config.MySql.Password;
        _integratedSecurityCheck.IsChecked = _config.MySql.IntegratedSecurity;

        ApplyTypeVisibility();
    }

    /// <summary>Показывает секцию настроек, соответствующую выбранному типу СУБД.</summary>
    private void ApplyTypeVisibility()
    {
        var selected = _dbTypeCombo.SelectedItem is DatabaseType t ? t : DatabaseType.SQLite;

        _sqliteGroup.IsVisible = selected == DatabaseType.SQLite;
        _mySqlGroup.IsVisible = selected == DatabaseType.MySQL;
    }

    /// <summary>Диалог выбора файла БД SQLite; результат записывается в поле пути.</summary>
    private async Task BrowseSqliteFileAsync()
    {
        IStorageFolder? startFolder = null;
        string? dir = SafeDirOf(_sqlitePathBox.Text ?? string.Empty) ?? AppConfigService.ConfigDirectory;
        if(!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            startFolder = await StorageProvider.TryGetFolderFromPathAsync(dir);

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Выберите файл базы данных SQLite",
            SuggestedFileName = string.IsNullOrWhiteSpace(_sqlitePathBox.Text)
                ? "data.db"
                : Path.GetFileName(_sqlitePathBox.Text),
            SuggestedStartLocation = startFolder,
            ShowOverwritePrompt = false,
            FileTypeChoices = new[]
            {
                new FilePickerFileType("SQLite DB") { Patterns = new[] { "*.db", "*.sqlite" } },
                FilePickerFileTypes.All
            }
        });

        string? path = file?.TryGetLocalPath();
        if(!string.IsNullOrEmpty(path))
            _sqlitePathBox.Text = path;
    }

    /// <summary>Пытается получить существующий каталог из указанного пути.</summary>
    private static string? SafeDirOf(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            return Directory.Exists(dir) ? dir : null;
        }
        catch { return null; }
    }

    /// <summary>Проверяет подключение с текущими параметрами и выводит результат в статусную строку.</summary>
    private void TestConnection()
    {
        var cfg = CollectFromUi();
        var (ok, msg) = DatabaseTester.Test(cfg);
        _statusLabel.Foreground = ok ? Brushes.Green : Brushes.Firebrick;
        _statusLabel.Text = msg;
    }

    /// <summary>Собирает конфигурацию из элементов управления, сохраняет её и показывает результат.</summary>
    private async Task SaveAsync()
    {
        try
        {
            var cfg = CollectFromUi();
            AppConfigService.Save(cfg);

            _statusLabel.Foreground = Brushes.Green;
            _statusLabel.Text = "Конфигурация сохранена.";

            await Dialogs.MessageAsync(this, "Сохранение", "Конфигурация успешно сохранена.");
        }
        catch(Exception ex)
        {
            _statusLabel.Foreground = Brushes.Firebrick;
            _statusLabel.Text = "Ошибка сохранения.";

            await Dialogs.MessageAsync(this, "Ошибка сохранения",
                $"Не удалось сохранить конфигурацию:\n{ex.Message}");
        }
    }

    /// <summary>Формирует объект конфигурации по значениям, введённым пользователем.</summary>
    private AppConfig CollectFromUi() => new()
    {
        DatabaseType = (DatabaseType)_dbTypeCombo.SelectedItem!,
        Sqlite = new SqliteSettings
        {
            DatabasePath = (_sqlitePathBox.Text ?? string.Empty).Trim()
        },
        MySql = new MySqlSettings
        {
            Server = (_serverBox.Text ?? string.Empty).Trim(),
            Port = (int)(_portBox.Value ?? 3306),
            Database = (_databaseBox.Text ?? string.Empty).Trim(),
            User = (_userBox.Text ?? string.Empty).Trim(),
            Password = _passwordBox.Text ?? string.Empty,
            IntegratedSecurity = _integratedSecurityCheck.IsChecked == true
        }
    };

    /// <summary>Открывает каталог с файлом конфигурации в файловом менеджере (xdg-open в Ubuntu).</summary>
    private void OpenConfigFolder()
    {
        try
        {
            Directory.CreateDirectory(AppConfigService.ConfigDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = AppConfigService.ConfigDirectory,
                UseShellExecute = true
            });
        }
        catch(Exception ex)
        {
            _statusLabel.Foreground = Brushes.Firebrick;
            _statusLabel.Text = $"Не удалось открыть папку: {ex.Message}";
        }
    }
}
