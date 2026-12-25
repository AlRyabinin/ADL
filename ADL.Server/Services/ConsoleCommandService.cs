using Microsoft.Extensions.Configuration;

using Adl.Server.Services.Network;
using ADL.Server.Authorization;
using ADL.Server.Infrastructure;
using AdlpLib.Persistence;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using System.Text.Json;

namespace ADL.Server.Services;

/// <summary>
/// Интерактивная консоль управления ADL Server.
/// Работает параллельно с веб-сервером и ADL Runtime.
/// </summary>
public sealed class ConsoleCommandService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostApplicationLifetime _applicationLifetime;
    private readonly AdlRuntimeService _runtime;
    private readonly ILogger<ConsoleCommandService> _logger;
    private readonly IConfiguration _configuration;
    private readonly AdlDataPaths _dataPaths;
    private readonly NetworkInterfaceService _networkInterfaceService;
    private readonly NetworkSettingsStore _networkSettingsStore;
    private readonly L2DeviceDiscoveryService _discoveryService;

    /// <summary>
    /// Адреса веб-интерфейса ADL Server.
    /// </summary>
    public IReadOnlyCollection<string> ServerAddresses { get; set; }
        = Array.Empty<string>();

    public ConsoleCommandService(
        IServiceScopeFactory scopeFactory,
        IHostApplicationLifetime applicationLifetime,
        AdlRuntimeService runtime,
        ILogger<ConsoleCommandService> logger,
        IConfiguration configuration,
        AdlDataPaths dataPaths,
        NetworkInterfaceService networkInterfaceService,
        NetworkSettingsStore networkSettingsStore,
        L2DeviceDiscoveryService discoveryService)
    {
        _scopeFactory = scopeFactory;
        _applicationLifetime = applicationLifetime;
        _runtime = runtime;
        _logger = logger;
        _configuration = configuration;
        _dataPaths = dataPaths;
        _networkInterfaceService = networkInterfaceService;
        _networkSettingsStore = networkSettingsStore;
        _discoveryService = discoveryService;
    }

    /// <summary>
    /// Запуск интерактивной консоли.
    /// </summary>
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        await Task.Yield();

        if(!Environment.UserInteractive || Console.IsInputRedirected)
        {
            _logger.LogInformation(
                "Interactive ADL console is unavailable. Console commands disabled.");

            return;
        }

        PrintBanner();

        while(!stoppingToken.IsCancellationRequested)
        {
            Console.Write("ADL> ");

            string? input;

            try
            {
                input = await Console.In.ReadLineAsync(stoppingToken);
            }
            catch(OperationCanceledException)
            {
                break;
            }
            catch(IOException ex)
            {
                _logger.LogWarning(
                    ex,
                    "ADL console input is unavailable.");

                break;
            }

            if(input == null)
                break;

            if(string.IsNullOrWhiteSpace(input))
                continue;

            try
            {
                await ExecuteCommandAsync(input.Trim(), stoppingToken);
            }
            catch(OperationCanceledException)
            {
                break;
            }
            catch(Exception ex)
            {
                Console.WriteLine(
                    $"Ошибка: {ex.GetBaseException().Message}");
            }

            Console.WriteLine();
        }

        _logger.LogInformation("ADL console stopped.");
    }

    /// <summary>
    /// Обработка введённой команды.
    /// </summary>
    private async Task ExecuteCommandAsync(
        string input,
        CancellationToken cancellationToken)
    {
        var args = input.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries);

        if(args.Length == 0)
            return;

        switch(args[0].ToLowerInvariant())
        {
            case "help":
                PrintHelp();
                break;

            case "status":
                await ShowStatusAsync(cancellationToken);
                break;

            case "permissions":
                PrintPermissions();
                break;

            case "database":
                await HandleDatabaseCommandAsync(args, cancellationToken);
                break;

            case "network":
                await HandleNetworkCommandAsync(args, cancellationToken);
                break;

            case "devices":
                await HandleDevicesCommandAsync(args, cancellationToken);
                break;

            case "users":
                await HandleUsersCommandAsync(
                    args,
                    cancellationToken);
                break;

            case "shutdown":
                Console.WriteLine("Остановка ADL Server...");
                _applicationLifetime.StopApplication();
                break;

            case "clear":
            case "cls":
                Console.Clear();
                PrintBanner();
                break;

            case "exit":
                Console.WriteLine(
                    "Для остановки сервера используйте команду shutdown.");

                break;

            default:
                Console.WriteLine(
                    $"Неизвестная команда: {args[0]}. Введите help.");

                break;
        }
    }

    /// <summary>
    /// Обрабатывает команды просмотра устройств ADL.
    /// Без аргументов открывает интерактивный список устройств.
    /// </summary>
    private async Task HandleDevicesCommandAsync(
        string[] args,
        CancellationToken cancellationToken)
    {
        if(args.Length == 1)
        {
            await BrowseDevicesAsync(cancellationToken);
            return;
        }

        switch(args[1].ToLowerInvariant())
        {
            case "list":
            case "refresh":
                PrintDevicesList();
                break;

            case "summary":
                PrintDevicesSummary();
                break;

            case "show":
                if(args.Length != 3 || !int.TryParse(args[2], out var number))
                {
                    Console.WriteLine("Использование: devices show <номер>");
                    return;
                }

                var devices = GetOrderedDevices();
                if(number < 1 || number > devices.Count)
                {
                    Console.WriteLine("Устройство с таким номером не найдено.");
                    return;
                }

                await ShowDeviceDetailsInNewWindowAsync(
                    devices[number - 1],
                    number,
                    cancellationToken);
                break;

            default:
                PrintDevicesHelp();
                break;
        }
    }

    /// <summary>
    /// Возвращает актуальный упорядоченный снимок обнаруженных устройств.
    /// </summary>
    private List<DeviceSnapshot> GetOrderedDevices()
    {
        return _runtime.GetDevices()
            .OrderBy(device => device.Address, StringComparer.OrdinalIgnoreCase)
            .ThenBy(device => device.Port)
            .ThenBy(device => device.Block)
            .ToList();
    }

    /// <summary>
    /// Открывает отдельный экран со списком устройств.
    /// Ввод номера открывает подробную карточку выбранного устройства.
    /// </summary>
    private async Task BrowseDevicesAsync(CancellationToken cancellationToken)
    {
        while(!cancellationToken.IsCancellationRequested)
        {
            Console.Clear();
            PrintDevicesSummary();
            PrintDevicesList();

            Console.WriteLine();
            Console.WriteLine("Введите номер устройства для просмотра подробностей.");
            Console.WriteLine("R — обновить список | 0 — вернуться в главное меню");
            Console.Write("Выбор: ");

            var input = await Console.In.ReadLineAsync(cancellationToken);
            if(input is null)
                return;

            input = input.Trim();
            if(input == "0")
                return;

            if(string.Equals(input, "R", StringComparison.OrdinalIgnoreCase))
                continue;

            if(!int.TryParse(input, out var number))
                continue;

            var devices = GetOrderedDevices();
            if(number < 1 || number > devices.Count)
                continue;

            await ShowDeviceDetailsInNewWindowAsync(
                devices[number - 1],
                number,
                cancellationToken);
        }
    }

    /// <summary>
    /// Показывает сводную информацию о найденных устройствах.
    /// </summary>
    private void PrintDevicesSummary()
    {
        var devices = GetOrderedDevices();

        Console.WriteLine("============================================================");
        Console.WriteLine("                    УСТРОЙСТВА ADL");
        Console.WriteLine("============================================================");
        Console.WriteLine($"ADL Runtime: {(_runtime.IsRunning ? "Работает" : "Остановлен")}");
        Console.WriteLine($"Интерфейс прослушивания: {_runtime.ActiveIp}");
        Console.WriteLine($"Зарегистрировано устройств: {devices.Count}");
    }

    /// <summary>
    /// Выводит таблицу обнаруженных устройств.
    /// </summary>
    private void PrintDevicesList()
    {
        var devices = GetOrderedDevices();

        Console.WriteLine();
        Console.WriteLine(" №  АДРЕС             ПОРТ   БЛОК  ТИП                         КАНАЛЫ  SID");
        Console.WriteLine(new string('-', 85));

        if(devices.Count == 0)
        {
            Console.WriteLine("Устройства пока не обнаружены.");
            Console.WriteLine("Проверьте выбранный интерфейс командой network show.");
            return;
        }

        for(var i = 0; i < devices.Count; i++)
        {
            var device = devices[i];
            Console.WriteLine(
                $"{i + 1,2}. {device.Address,-16} {device.Port,5} " +
                $"{device.Block,5}  {Limit(device.Type, 27),-27} " +
                $"{device.Channels,6}  {device.SystemId:X8}");
        }
    }

    /// <summary>
    /// Считывает параметры выбранного устройства и открывает подробную информацию
    /// в отдельном окне консоли. Главное окно остаётся на экране списка устройств.
    /// </summary>
    private async Task ShowDeviceDetailsInNewWindowAsync(
        DeviceSnapshot device,
        int number,
        CancellationToken cancellationToken)
    {
        Console.WriteLine();
        Console.WriteLine($"Чтение параметров устройства {device.Address}:{device.Port}...");

        var result = await _runtime.ReadDeviceParametersAsync(
            device.Address,
            device.Port,
            cancellationToken);

        var view = new DeviceConsoleViewData
        {
            Number = number,
            Type = device.Type ?? string.Empty,
            Address = device.Address ?? string.Empty,
            Port = device.Port,
            Block = device.Block,
            Channels = device.Channels,
            SystemId = device.SystemId.ToString("X8"),
            Uuid = device.Uuid.ToString(),
            Online = device.Online,
            InactiveFor = FormatInactiveTime(device.InactiveFor),
            Sid = result.Parameters?.Sid ?? string.Empty,
            ReadUuid = result.Parameters?.Uuid ?? string.Empty,
            Mac = result.Parameters?.Mac ?? string.Empty,
            Ip = result.Parameters?.Ip ?? string.Empty,
            Mask = result.Parameters?.Mask ?? string.Empty,
            Gateway = result.Parameters?.Gateway ?? string.Empty,
            ReadError = result.Parameters is null ? result.Error : null
        };

        if(!DeviceConsoleViewer.Open(view))
        {
            Console.WriteLine("Не удалось открыть отдельное окно консоли. Подробности:");
            DeviceConsoleViewer.Print(view);
            Console.WriteLine("Нажмите любую клавишу для возврата к списку...");
            Console.ReadKey(intercept: true);
        }
    }

    /// <summary>
    /// Выводит отдельный параметр устройства, обозначая незаполненные значения.
    /// </summary>
    private static void PrintDeviceParameter(string name, string value)
    {
        Console.WriteLine($"{name,-8}: {(string.IsNullOrWhiteSpace(value) ? "не задан" : value)}");
    }

    /// <summary>
    /// Форматирует время, прошедшее с последней активности устройства.
    /// </summary>
    private static string FormatInactiveTime(long milliseconds)
    {
        var elapsed = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        if(elapsed.TotalDays >= 1)
            return $"{(int)elapsed.TotalDays} д. {elapsed:hh\\:mm\\:ss}";

        return elapsed.ToString(@"hh\:mm\:ss");
    }

    /// <summary>
    /// Выводит справку по командам просмотра устройств.
    /// </summary>
    private static void PrintDevicesHelp()
    {
        Console.WriteLine("УСТРОЙСТВА ADL:");
        Console.WriteLine("devices          — интерактивный просмотр устройств");
        Console.WriteLine("devices list     — вывести список устройств");
        Console.WriteLine("devices summary  — сводная информация о Runtime и устройствах");
        Console.WriteLine("devices show <n> — подробная информация об устройстве № n");
        Console.WriteLine("Выбор номера открывает подробную карточку в отдельном окне консоли.");
        Console.WriteLine("В списке: R — обновить, 0 — назад.");
    }

    /// <summary>
    /// Команды управления пользователями.
    /// </summary>
    private async Task HandleUsersCommandAsync(
        string[] args,
        CancellationToken cancellationToken)
    {
        if(args.Length < 2)
        {
            PrintUsersHelp();
            return;
        }

        switch(args[1].ToLowerInvariant())
        {
            case "list":
                await ListUsersAsync(cancellationToken);
                break;

            case "permissions":
                if(args.Length != 3)
                {
                    Console.WriteLine(
                        "Использование: users permissions <login>");
                    return;
                }

                await ShowUserPermissionsAsync(
                    args[2],
                    cancellationToken);
                break;

            case "grant-all":
                if(args.Length != 3)
                {
                    Console.WriteLine(
                        "Использование: users grant-all <login>");
                    return;
                }

                await GrantAllPermissionsAsync(
                    args[2],
                    cancellationToken);
                break;

            case "revoke-all":
                if(args.Length != 3)
                {
                    Console.WriteLine(
                        "Использование: users revoke-all <login>");
                    return;
                }

                await RevokeAllPermissionsAsync(
                    args[2],
                    cancellationToken);
                break;

            case "grant":
                if(args.Length != 4)
                {
                    Console.WriteLine(
                        "Использование: users grant <login> <permission>");
                    return;
                }

                await GrantPermissionAsync(
                    args[2],
                    args[3],
                    cancellationToken);
                break;

            case "revoke":
                if(args.Length != 4)
                {
                    Console.WriteLine(
                        "Использование: users revoke <login> <permission>");
                    return;
                }

                await RevokePermissionAsync(
                    args[2],
                    args[3],
                    cancellationToken);
                break;

            default:
                PrintUsersHelp();
                break;
        }
    }

    /// <summary>
    /// Обрабатывает команды управления подключением к базе данных.
    /// </summary>
    private async Task HandleDatabaseCommandAsync(string[] args, CancellationToken cancellationToken)
    {
        if(args.Length != 2)
        {
            PrintDatabaseHelp();
            return;
        }

        switch(args[1].ToLowerInvariant())
        {
            case "show":
                ShowDatabaseSettings();
                break;
            case "test":
                await TestDatabaseConnectionAsync(cancellationToken);
                break;
            case "edit":
                await EditDatabaseSettingsAsync(cancellationToken);
                break;
            default:
                PrintDatabaseHelp();
                break;
        }
    }

    /// <summary>
    /// Показывает действующие настройки подключения без вывода пароля.
    /// </summary>
    private void ShowDatabaseSettings()
    {
        var provider = _configuration["Database:Provider"] ?? "SQLite";
        var connectionString = _configuration.GetConnectionString("Adl");

        Console.WriteLine();
        Console.WriteLine("ПОДКЛЮЧЕНИЕ К БАЗЕ ДАННЫХ");
        Console.WriteLine($"Провайдер: {provider}");

        if(string.Equals(provider, "MySQL", StringComparison.OrdinalIgnoreCase))
        {
            if(string.IsNullOrWhiteSpace(connectionString))
            {
                Console.WriteLine("Строка подключения не задана.");
                return;
            }

            var csb = new MySqlConnectionStringBuilder(connectionString);
            Console.WriteLine($"Сервер: {csb.Server}");
            Console.WriteLine($"Порт: {csb.Port}");
            Console.WriteLine($"База данных: {csb.Database}");
            Console.WriteLine($"Пользователь: {csb.UserID}");
            Console.WriteLine($"Пароль: {(string.IsNullOrEmpty(csb.Password) ? "<не задан>" : "********")}");
        }
        else
        {
            if(string.IsNullOrWhiteSpace(connectionString))
                connectionString = $"Data Source={_dataPaths.SqliteDatabaseFilePath};Foreign Keys=True";

            var csb = new SqliteConnectionStringBuilder(connectionString);
            Console.WriteLine($"Файл: {csb.DataSource}");
        }

        Console.WriteLine("Для изменения: database edit");
    }

    /// <summary>
    /// Проверяет текущее подключение к базе данных.
    /// </summary>
    private async Task TestDatabaseConnectionAsync(CancellationToken cancellationToken)
    {
        var provider = _configuration["Database:Provider"] ?? "SQLite";
        var connectionString = _configuration.GetConnectionString("Adl");

        try
        {
            if(string.Equals(provider, "MySQL", StringComparison.OrdinalIgnoreCase))
            {
                if(string.IsNullOrWhiteSpace(connectionString))
                    throw new InvalidOperationException("ConnectionStrings:Adl не задана.");

                await using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);
            }
            else
            {
                if(string.IsNullOrWhiteSpace(connectionString))
                    connectionString = $"Data Source={_dataPaths.SqliteDatabaseFilePath};Foreign Keys=True";

                var csb = new SqliteConnectionStringBuilder(connectionString);
                var path = csb.DataSource;
                if(!Path.IsPathRooted(path))
                    csb.DataSource = _dataPaths.ResolvePath(path);

                await using var connection = new SqliteConnection(csb.ConnectionString);
                await connection.OpenAsync(cancellationToken);
            }

            Console.WriteLine("Подключение успешно установлено.");
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Ошибка подключения: {ex.GetBaseException().Message}");
        }
    }

    /// <summary>
    /// Интерактивно изменяет, проверяет и сохраняет параметры БД.
    /// </summary>
    private async Task EditDatabaseSettingsAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine();
        Console.WriteLine("ИЗМЕНЕНИЕ ПОДКЛЮЧЕНИЯ К БД");
        Console.WriteLine("Провайдер: 1 — SQLite, 2 — MySQL");

        var providerChoice = ReadValue("Выберите провайдер [1]", "1");
        var provider = providerChoice == "2" ? "MySQL" : "SQLite";
        string connectionString;

        if(provider == "MySQL")
        {
            var current = _configuration.GetConnectionString("Adl") ?? "";
            var old = new MySqlConnectionStringBuilder(current);

            var server = ReadValue("Сервер", old.Server == "localhost" ? "127.0.0.1" : old.Server);
            var portText = ReadValue("Порт", old.Port.ToString());
            if(!uint.TryParse(portText, out var port) || port is < 1 or > 65535)
            {
                Console.WriteLine("Некорректный порт.");
                return;
            }

            var database = ReadValue("Имя базы данных", old.Database);
            var user = ReadValue("Пользователь", old.UserID);
            var password = ReadSecret("Пароль (Enter — оставить текущий)");
            if(password == null)
                password = old.Password;

            if(string.IsNullOrWhiteSpace(server) ||
               string.IsNullOrWhiteSpace(database) ||
               string.IsNullOrWhiteSpace(user))
            {
                Console.WriteLine("Сервер, база данных и пользователь обязательны.");
                return;
            }

            connectionString = new MySqlConnectionStringBuilder
            {
                Server = server,
                Port = port,
                Database = database,
                UserID = user,
                Password = password,
                GuidFormat = MySqlGuidFormat.None
            }.ConnectionString;
        }
        else
        {
            var current = _configuration.GetConnectionString("Adl");
            var oldPath = string.IsNullOrWhiteSpace(current)
                ? _dataPaths.SqliteDatabaseFilePath
                : new SqliteConnectionStringBuilder(current).DataSource;

            var path = ReadValue("Путь к файлу SQLite", oldPath);
            if(string.IsNullOrWhiteSpace(path))
            {
                Console.WriteLine("Путь к файлу не задан.");
                return;
            }

            if(!Path.IsPathRooted(path))
                path = _dataPaths.ResolvePath(path);

            var directory = Path.GetDirectoryName(path);
            if(!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                ForeignKeys = true
            }.ConnectionString;
        }

        Console.Write("Проверить новое подключение перед сохранением? [Y/n]: ");
        var answer = (Console.ReadLine() ?? "").Trim();
        if(!string.Equals(answer, "n", StringComparison.OrdinalIgnoreCase) &&
           !string.Equals(answer, "no", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if(provider == "MySQL")
                {
                    await using var connection = new MySqlConnection(connectionString);
                    await connection.OpenAsync(cancellationToken);
                }
                else
                {
                    await using var connection = new SqliteConnection(connectionString);
                    await connection.OpenAsync(cancellationToken);
                }
                Console.WriteLine("Проверка подключения успешна.");
            }
            catch(Exception ex)
            {
                Console.WriteLine($"Проверка не пройдена: {ex.GetBaseException().Message}");
                Console.Write("Сохранить настройки несмотря на ошибку? Введите YES: ");
                if(!string.Equals(Console.ReadLine()?.Trim(), "YES", StringComparison.Ordinal))
                {
                    Console.WriteLine("Изменения отменены.");
                    return;
                }
            }
        }

        var settings = new
        {
            Database = new
            {
                Provider = provider,
                ApplyMigrationsOnStartup = _configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup")
            },
            ConnectionStrings = new { Adl = connectionString }
        };

        var pathSettings = _dataPaths.DatabaseSettingsFilePath;
        var tempPath = pathSettings + ".tmp";
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(tempPath, json, cancellationToken);
        File.Move(tempPath, pathSettings, true);

        Console.WriteLine($"Настройки сохранены: {pathSettings}");
        Console.WriteLine("Для применения нового подключения перезапустите ADL Server (shutdown, затем запуск).");
    }

    /// <summary>
    /// Обрабатывает команды выбора интерфейса для сетевого ядра ADL.
    /// </summary>
    private async Task HandleNetworkCommandAsync(string[] args, CancellationToken cancellationToken)
    {
        if(args.Length != 2)
        {
            PrintNetworkHelp();
            return;
        }

        switch(args[1].ToLowerInvariant())
        {
            case "list":
            case "refresh":
                await ListNetworkInterfacesAsync(cancellationToken);
                break;
            case "show":
                await ShowNetworkSettingsAsync(cancellationToken);
                break;
            case "select":
                await SelectNetworkInterfaceAsync(cancellationToken);
                break;
            default:
                PrintNetworkHelp();
                break;
        }
    }

    /// <summary>
    /// Выводит список подходящих сетевых интерфейсов.
    /// </summary>
    private async Task ListNetworkInterfacesAsync(CancellationToken cancellationToken)
    {
        var interfaces = _networkInterfaceService.GetInterfaces().ToList();
        var settings = await _networkSettingsStore.LoadAsync(cancellationToken);

        Console.WriteLine();
        Console.WriteLine("ДОСТУПНЫЕ СЕТЕВЫЕ ИНТЕРФЕЙСЫ");
        Console.WriteLine(" №  Состояние  IPv4             Интерфейс");
        Console.WriteLine(new string('-', 75));

        for(var i = 0; i < interfaces.Count; i++)
        {
            var item = interfaces[i];
            var selected = settings.IsConfigured &&
                item.Id == settings.InterfaceId &&
                item.AddressText == settings.IPv4Address;

            Console.WriteLine(
                $"{i + 1,2}. {(item.IsOperational ? "Подключён" : "Отключён"),-10} " +
                $"{item.AddressText,-16} {item.Name} {(selected ? "[ТЕКУЩИЙ]" : "")}");
            Console.WriteLine($"    {item.Description} | Маска: {item.SubnetMaskText} | MAC: {item.MacAddress}");
        }

        if(interfaces.Count == 0)
            Console.WriteLine("Подходящие интерфейсы не обнаружены.");
    }

    /// <summary>
    /// Показывает сохранённый и фактически используемый адрес ADL.
    /// </summary>
    private async Task ShowNetworkSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await _networkSettingsStore.LoadAsync(cancellationToken);

        Console.WriteLine();
        Console.WriteLine("СЕТЕВЫЕ НАСТРОЙКИ ADL");
        Console.WriteLine($"Runtime: {(_runtime.IsRunning ? "Работает" : "Остановлен")}");
        Console.WriteLine($"Активный IP: {_runtime.ActiveIp}");

        if(settings.IsConfigured)
        {
            Console.WriteLine($"Сохранённый интерфейс: {settings.InterfaceId}");
            Console.WriteLine($"Сохранённый IPv4: {settings.IPv4Address}");
        }
        else
        {
            Console.WriteLine("Интерфейс явно не выбран (используются настройки по умолчанию).");
        }
    }

    /// <summary>
    /// Позволяет выбрать интерфейс по номеру и применяет его к ADL Runtime.
    /// </summary>
    private async Task SelectNetworkInterfaceAsync(CancellationToken cancellationToken)
    {
        var interfaces = _networkInterfaceService.GetInterfaces().ToList();
        if(interfaces.Count == 0)
        {
            Console.WriteLine("Подходящие интерфейсы не обнаружены.");
            return;
        }

        await ListNetworkInterfacesAsync(cancellationToken);
        Console.Write("Введите номер интерфейса: ");
        if(!int.TryParse(Console.ReadLine(), out var index) ||
           index < 1 || index > interfaces.Count)
        {
            Console.WriteLine("Некорректный номер интерфейса.");
            return;
        }

        var selected = interfaces[index - 1];
        if(!selected.IsOperational)
        {
            Console.WriteLine("Интерфейс отключён. Выберите подключённый интерфейс.");
            return;
        }

        var current = _networkInterfaceService.Find(selected.Id, selected.AddressText);
        if(current is null || !current.IsOperational)
        {
            Console.WriteLine("Интерфейс больше недоступен. Выполните network refresh.");
            return;
        }

        var settings = new NetworkSettings
        {
            InterfaceId = current.Id,
            IPv4Address = current.AddressText
        };

        Console.WriteLine($"Переключение ADL на {current.Name} ({current.AddressText})...");
        if(!await _runtime.ApplyNetworkSettingsAsync(settings, cancellationToken))
        {
            Console.WriteLine($"Не удалось применить настройки: {_runtime.LastError}");
            return;
        }

        Console.WriteLine($"Сетевое ядро ADL запущено на {_runtime.ActiveIp}.");
    }

    /// <summary>
    /// Запрашивает значение, используя указанное значение по умолчанию при пустом вводе.
    /// </summary>
    private static string ReadValue(string prompt, string defaultValue)
    {
        Console.Write($"{prompt} [{defaultValue}]: ");
        var value = Console.ReadLine();
        return string.IsNullOrWhiteSpace(value) ? defaultValue : value.Trim();
    }

    /// <summary>
    /// Считывает пароль без отображения вводимых символов.
    /// Возвращает null, если пользователь оставил поле пустым.
    /// </summary>
    private static string? ReadSecret(string prompt)
    {
        Console.Write($"{prompt}: ");
        var chars = new List<char>();

        while(true)
        {
            var key = Console.ReadKey(intercept: true);
            if(key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }
            if(key.Key == ConsoleKey.Backspace)
            {
                if(chars.Count > 0)
                    chars.RemoveAt(chars.Count - 1);
                continue;
            }
            if(!char.IsControl(key.KeyChar))
                chars.Add(key.KeyChar);
        }

        return chars.Count == 0 ? null : new string(chars.ToArray());
    }

    /// <summary>
    /// Выводит справку по командам управления базой данных.
    /// </summary>
    private static void PrintDatabaseHelp()
    {
        Console.WriteLine("БАЗА ДАННЫХ:");
        Console.WriteLine("database show  — текущие параметры подключения");
        Console.WriteLine("database test  — проверка текущего подключения");
        Console.WriteLine("database edit  — изменение и сохранение подключения");
    }

    /// <summary>
    /// Выводит справку по сетевым командам.
    /// </summary>
    private static void PrintNetworkHelp()
    {
        Console.WriteLine("СЕТЬ ADL:");
        Console.WriteLine("network list    — список доступных интерфейсов");
        Console.WriteLine("network refresh — обновить список интерфейсов");
        Console.WriteLine("network show    — текущие настройки сети");
        Console.WriteLine("network select  — выбрать интерфейс и применить его");
    }

    /// <summary>
    /// Вывод списка пользователей.
    /// </summary>
    private async Task ListUsersAsync(
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var userService =
            scope.ServiceProvider.GetRequiredService<UserService>();

        var users = await userService.GetAllAsync(cancellationToken);

        Console.WriteLine();
        Console.WriteLine(
            $"{"ID",-8} {"LOGIN",-20} {"ФИО",-35} {"ПРАВ",-8}");

        Console.WriteLine(new string('-', 75));

        foreach(var user in users)
        {
            Console.WriteLine(
                $"{user.Id,-8} " +
                $"{user.Login,-20} " +
                $"{Limit(user.FIO, 33),-35} " +
                $"{user.Permissions.Count,-8}");
        }

        Console.WriteLine();
        Console.WriteLine($"Всего пользователей: {users.Count}");
    }

    /// <summary>
    /// Просмотр разрешений пользователя.
    /// </summary>
    private async Task ShowUserPermissionsAsync(
        string login,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var userService =
            scope.ServiceProvider.GetRequiredService<UserService>();

        var user = await FindUserAsync(
            userService,
            login,
            cancellationToken);

        if(user == null)
        {
            Console.WriteLine($"Пользователь '{login}' не найден.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine($"Пользователь: {user.Login}");
        Console.WriteLine($"ФИО: {user.FIO}");
        Console.WriteLine();

        var assigned = user.Permissions.ToHashSet(
            StringComparer.Ordinal);

        foreach(var group in AdlPermissions.All.GroupBy(x => x.Category))
        {
            Console.WriteLine($"[{group.Key}]");

            foreach(var permission in group)
            {
                var mark = assigned.Contains(permission.Code)
                    ? "[+]"
                    : "[-]";

                Console.WriteLine(
                    $" {mark} {permission.Code} — {permission.Name}");
            }

            Console.WriteLine();
        }

        Console.WriteLine(
            $"Назначено: {assigned.Count} из {AdlPermissions.All.Count}");
    }

    /// <summary>
    /// Назначение всех доступных разрешений.
    /// </summary>
    private async Task GrantAllPermissionsAsync(
        string login,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var userService =
            scope.ServiceProvider.GetRequiredService<UserService>();

        var user = await FindUserAsync(
            userService,
            login,
            cancellationToken);

        if(user == null)
        {
            Console.WriteLine($"Пользователь '{login}' не найден.");
            return;
        }

        var permissions = AdlPermissions.All
            .Select(x => x.Code)
            .ToArray();

        await userService.SetPermissionsAsync(
            user.Id,
            permissions,
            cancellationToken);

        Console.WriteLine();
        Console.WriteLine(
            $"Все разрешения назначены пользователю '{user.Login}'.");

        Console.WriteLine(
            $"Назначено разрешений: {permissions.Length}");
    }

    /// <summary>
    /// Удаление всех разрешений пользователя.
    /// </summary>
    private async Task RevokeAllPermissionsAsync(
        string login,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var userService =
            scope.ServiceProvider.GetRequiredService<UserService>();

        var user = await FindUserAsync(
            userService,
            login,
            cancellationToken);

        if(user == null)
        {
            Console.WriteLine($"Пользователь '{login}' не найден.");
            return;
        }

        Console.Write(
            $"Удалить все разрешения пользователя '{user.Login}'? Введите YES: ");

        var confirmation = await Console.In.ReadLineAsync(
            cancellationToken);

        if(!string.Equals(
                confirmation?.Trim(),
                "YES",
                StringComparison.Ordinal))
        {
            Console.WriteLine("Операция отменена.");
            return;
        }

        await userService.SetPermissionsAsync(
            user.Id,
            Array.Empty<string>(),
            cancellationToken);

        Console.WriteLine(
            $"Все разрешения пользователя '{user.Login}' удалены.");
    }

    /// <summary>
    /// Назначение одного разрешения.
    /// </summary>
    private async Task GrantPermissionAsync(
        string login,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        var permission = AdlPermissions.All.FirstOrDefault(
            x => string.Equals(
                x.Code,
                permissionCode,
                StringComparison.Ordinal));

        if(permission == null)
        {
            Console.WriteLine(
                $"Разрешение '{permissionCode}' отсутствует в каталоге ADL.");

            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();

        var userService =
            scope.ServiceProvider.GetRequiredService<UserService>();

        var user = await FindUserAsync(
            userService,
            login,
            cancellationToken);

        if(user == null)
        {
            Console.WriteLine($"Пользователь '{login}' не найден.");
            return;
        }

        var permissions = user.Permissions
            .Append(permissionCode)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        await userService.SetPermissionsAsync(
            user.Id,
            permissions,
            cancellationToken);

        Console.WriteLine(
            $"Разрешение '{permissionCode}' назначено пользователю '{user.Login}'.");
    }

    /// <summary>
    /// Отзыв одного разрешения.
    /// </summary>
    private async Task RevokePermissionAsync(
        string login,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var userService =
            scope.ServiceProvider.GetRequiredService<UserService>();

        var user = await FindUserAsync(
            userService,
            login,
            cancellationToken);

        if(user == null)
        {
            Console.WriteLine($"Пользователь '{login}' не найден.");
            return;
        }

        if(!user.Permissions.Contains(
                permissionCode,
                StringComparer.Ordinal))
        {
            Console.WriteLine(
                $"У пользователя '{user.Login}' нет права '{permissionCode}'.");

            return;
        }

        var permissions = user.Permissions
            .Where(x => !string.Equals(
                x,
                permissionCode,
                StringComparison.Ordinal))
            .ToArray();

        await userService.SetPermissionsAsync(
            user.Id,
            permissions,
            cancellationToken);

        Console.WriteLine(
            $"Разрешение '{permissionCode}' отозвано у '{user.Login}'.");
    }

    /// <summary>
    /// Поиск пользователя по логину.
    /// </summary>
    private static async Task<UserDto?> FindUserAsync(
        UserService userService,
        string login,
        CancellationToken cancellationToken)
    {
        var users = await userService.GetAllAsync(cancellationToken);

        return users.FirstOrDefault(
            x => string.Equals(
                x.Login,
                login,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Вывод списка всех разрешений.
    /// </summary>
    private static void PrintPermissions()
    {
        Console.WriteLine();
        Console.WriteLine("ДОСТУПНЫЕ РАЗРЕШЕНИЯ ADL");
        Console.WriteLine(new string('-', 60));

        foreach(var group in AdlPermissions.All.GroupBy(x => x.Category))
        {
            Console.WriteLine();
            Console.WriteLine($"[{group.Key}]");

            foreach(var permission in group)
            {
                Console.WriteLine(
                    $"  {permission.Code} — {permission.Name}");
            }
        }

        Console.WriteLine();
        Console.WriteLine(
            $"Всего разрешений: {AdlPermissions.All.Count}");
    }

    /// <summary>
    /// Проверка состояния базы данных и ADL Runtime.
    /// </summary>
    private async Task ShowStatusAsync(
        CancellationToken cancellationToken)
    {
        Console.WriteLine();
        Console.WriteLine("СОСТОЯНИЕ ADL SERVER");
        Console.WriteLine(new string('-', 45));

        Console.WriteLine("ADL Runtime: " +
            (_runtime.IsRunning ? "Работает" : "Остановлен"));

        Console.WriteLine("Адреса сервера:");

        if(ServerAddresses.Count == 0)
        {
            Console.WriteLine("  Не определены");
        }
        else
        {
            foreach(var address in ServerAddresses)
                Console.WriteLine($"  {address}");
        }

        Console.WriteLine("ADL IP: " +
            _runtime.ActiveIp);

        var networkSettings = await _networkSettingsStore.LoadAsync(cancellationToken);
        var discoveryMode = networkSettings.DiscoveryMode switch
        {
            DeviceDiscoveryMode.Udp => "UDP",
            DeviceDiscoveryMode.L2 => "Ethernet Capture",
            DeviceDiscoveryMode.Both => "UDP + Ethernet Capture",
            _ => networkSettings.DiscoveryMode.ToString()
        };
        Console.WriteLine($"Режим обнаружения: {discoveryMode}");
        if(networkSettings.DiscoveryMode != DeviceDiscoveryMode.Udp)
        {
            Console.WriteLine($"Интерфейс захвата: {networkSettings.DiscoveryInterface ?? \"не выбран\"}");
            Console.WriteLine($"Ethernet Capture: {(_discoveryService.LastError is null ? \"активен\" : \"ошибка\")}");
            if(!string.IsNullOrWhiteSpace(_discoveryService.LastError))
                Console.WriteLine($"Ошибка захвата: {_discoveryService.LastError}");
        }

        Console.WriteLine("Обнаружено устройств: " +
            _runtime.GetDevices().Count);

        await using var scope = _scopeFactory.CreateAsyncScope();

        var dbFactory = scope.ServiceProvider
            .GetRequiredService<IDbContextFactory<AdlpDbContext>>();

        try
        {
            await using var db =
                await dbFactory.CreateDbContextAsync(cancellationToken);

            var connected = await db.Database.CanConnectAsync(
                cancellationToken);

            Console.WriteLine("База данных: " +
                (connected ? "Подключена" : "Недоступна"));

            Console.WriteLine("Провайдер: " +
                db.Database.ProviderName);
        }
        catch(Exception ex)
        {
            Console.WriteLine(
                "База данных: Ошибка подключения — " +
                ex.GetBaseException().Message);
        }
    }

    /// <summary>
    /// Главная справка.
    /// </summary>
    private static void PrintHelp()
    {
        Console.WriteLine();
        Console.WriteLine("КОМАНДЫ ADL SERVER");
        Console.WriteLine(new string('-', 50));

        Console.WriteLine("help                  Справка");
        Console.WriteLine("status                Состояние сервера");
        Console.WriteLine("permissions list      Список разрешений");
        Console.WriteLine("users list            Список пользователей");
        Console.WriteLine("database <command>    Управление подключением к БД");
        Console.WriteLine("network <command>     Настройка интерфейса ADL");
        Console.WriteLine("devices               Просмотр обнаруженных устройств ADL");

        Console.WriteLine();
        PrintUsersHelp();
        Console.WriteLine();
        PrintDatabaseHelp();
        Console.WriteLine();
        PrintNetworkHelp();
        Console.WriteLine();
        PrintDevicesHelp();

        Console.WriteLine();
        Console.WriteLine("clear                 Очистить консоль");
        Console.WriteLine("shutdown              Остановить ADL Server");
    }

    /// <summary>
    /// Справка по пользовательским командам.
    /// </summary>
    private static void PrintUsersHelp()
    {
        Console.WriteLine("ПОЛЬЗОВАТЕЛИ:");

        Console.WriteLine("users list");
        Console.WriteLine("    Список пользователей");

        Console.WriteLine("users permissions <login>");
        Console.WriteLine("    Просмотр разрешений пользователя");

        Console.WriteLine("users grant-all <login>");
        Console.WriteLine("    Назначить все разрешения");

        Console.WriteLine("users revoke-all <login>");
        Console.WriteLine("    Удалить все разрешения");

        Console.WriteLine("users grant <login> <permission>");
        Console.WriteLine("    Назначить конкретное разрешение");

        Console.WriteLine("users revoke <login> <permission>");
        Console.WriteLine("    Отозвать конкретное разрешение");
    }

    /// <summary>
    /// Приветственное сообщение.
    /// </summary>
    private static void PrintBanner()
    {
        Console.WriteLine();
        Console.WriteLine("==============================================");
        Console.WriteLine("              ADL SERVER CONSOLE");
        Console.WriteLine("==============================================");
        Console.WriteLine("Управление сервером через локальную консоль.");
        Console.WriteLine("Введите help для просмотра команд.");
        Console.WriteLine();
    }

    /// <summary>
    /// Ограничение длины выводимого текста.
    /// </summary>
    private static string Limit(string value, int maxLength)
    {
        if(value.Length <= maxLength)
            return value;

        return value[..(maxLength - 3)] + "...";
    }
}
