
using ADL.Server.Authorization;
using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore;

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

    public ConsoleCommandService(
        IServiceScopeFactory scopeFactory,
        IHostApplicationLifetime applicationLifetime,
        AdlRuntimeService runtime,
        ILogger<ConsoleCommandService> logger)
    {
        _scopeFactory = scopeFactory;
        _applicationLifetime = applicationLifetime;
        _runtime = runtime;
        _logger = logger;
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

        Console.WriteLine("ADL IP: " +
            _runtime.ActiveIp);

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

        Console.WriteLine();
        PrintUsersHelp();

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
