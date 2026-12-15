using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace ADL.Server.Services;

/// <summary>
/// Данные, передаваемые в отдельное окно просмотра устройства.
/// </summary>
public sealed class DeviceConsoleViewData
{
    public int Number { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public int Port { get; set; }
    public int Block { get; set; }
    public int Channels { get; set; }
    public string SystemId { get; set; } = string.Empty;
    public string Uuid { get; set; } = string.Empty;
    public bool Online { get; set; }
    public string InactiveFor { get; set; } = string.Empty;
    public string Sid { get; set; } = string.Empty;
    public string ReadUuid { get; set; } = string.Empty;
    public string Mac { get; set; } = string.Empty;
    public string Ip { get; set; } = string.Empty;
    public string Mask { get; set; } = string.Empty;
    public string Gateway { get; set; } = string.Empty;
    public string? ReadError { get; set; }
}

/// <summary>
/// Запускает отдельное окно терминала для просмотра параметров устройства.
/// Поддерживает Windows Console и терминалы графической среды Linux.
/// </summary>
public static class DeviceConsoleViewer
{
    private const string ViewerArgument = "--device-viewer";

    /// <summary>
    /// Проверяет режим запуска и отображает карточку устройства в дочернем процессе.
    /// </summary>
    public static bool TryRun(string[] args)
    {
        if(args.Length != 2 || !string.Equals(args[0], ViewerArgument, StringComparison.Ordinal))
            return false;

        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(args[1]));
            var data = JsonSerializer.Deserialize<DeviceConsoleViewData>(json);
            if(data is null)
                return true;

            if(OperatingSystem.IsWindows())
            {
                try { Console.Title = $"ADL — устройство {data.Address}"; }
                catch { /* Заголовок окна не влияет на просмотр устройства. */ }
            }

            try { Console.Clear(); }
            catch { /* Некоторые терминалы не поддерживают очистку экрана. */ }

            Print(data);
            Console.WriteLine();
            Console.WriteLine("Нажмите любую клавишу, чтобы закрыть это окно...");
            Console.ReadKey(intercept: true);
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Не удалось открыть карточку устройства: {ex.Message}");
            Console.WriteLine("Нажмите любую клавишу для закрытия...");
            try { Console.ReadKey(intercept: true); }
            catch { /* Процесс всё равно должен завершиться. */ }
        }

        return true;
    }

    /// <summary>
    /// Открывает карточку устройства в отдельном терминале.
    /// На Linux требуется активный графический сеанс (GNOME/Wayland/X11).
    /// </summary>
    public static bool Open(DeviceConsoleViewData data)
    {
        var processPath = Environment.ProcessPath;
        if(string.IsNullOrWhiteSpace(processPath))
            return false;

        var entryAssemblyName = Assembly.GetEntryAssembly()?.GetName().Name;

        var assemblyPath = string.IsNullOrWhiteSpace(entryAssemblyName)
            ? null
            : Path.Combine(
                AppContext.BaseDirectory,
                $"{entryAssemblyName}.dll");

        var arguments = BuildViewerArguments(processPath, assemblyPath, data);
        if(arguments is null)
            return false;

        if(OperatingSystem.IsWindows())
            return OpenWindows(processPath, arguments);

        if(OperatingSystem.IsLinux())
            return OpenLinux(processPath, arguments);

        return false;
    }

    private static List<string>? BuildViewerArguments(
        string processPath,
        string? assemblyPath,
        DeviceConsoleViewData data)
    {
        var arguments = new List<string>();

        // При запуске через dotnet run процессом-хостом является dotnet.
        // В этом случае путь к DLL приложения передаётся первым аргументом.
        if(string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            if(string.IsNullOrWhiteSpace(assemblyPath))
                return null;
            arguments.Add(assemblyPath);
        }

        arguments.Add(ViewerArgument);
        arguments.Add(Convert.ToBase64String(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data))));

        return arguments;
    }

    private static bool OpenWindows(string processPath, IReadOnlyList<string> arguments)
    {
        var command = new StringBuilder();
        command.Append("start \"\" ").Append(Quote(processPath));
        foreach(var argument in arguments)
            command.Append(' ').Append(Quote(argument));

        var cmdPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "cmd.exe");

        var startInfo = new ProcessStartInfo
        {
            FileName = cmdPath,
            Arguments = "/c " + command,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        };

        try
        {
            Process.Start(startInfo);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool OpenLinux(string processPath, IReadOnlyList<string> arguments)
    {
        // systemd-служба обычно не имеет доступа к пользовательскому графическому сеансу.
        if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY")) &&
           string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            return false;
        }

        var terminals = new[] { "ptyxis", "gnome-terminal", "kgx" };

        foreach(var terminal in terminals)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = terminal,
                UseShellExecute = false,
                WorkingDirectory = AppContext.BaseDirectory
            };

            if(string.Equals(terminal, "ptyxis", StringComparison.Ordinal))
            {
                // Ptyxis accepts the command and its arguments after --.
                startInfo.ArgumentList.Add("--");
                startInfo.ArgumentList.Add(processPath);
                foreach(var argument in arguments)
                    startInfo.ArgumentList.Add(argument);
            }
            else if(string.Equals(terminal, "gnome-terminal", StringComparison.Ordinal))
            {
                startInfo.ArgumentList.Add("--window");
                startInfo.ArgumentList.Add("--wait");
                startInfo.ArgumentList.Add("--");
                startInfo.ArgumentList.Add(processPath);
                foreach(var argument in arguments)
                    startInfo.ArgumentList.Add(argument);
            }
            else
            {
                // GNOME Console (kgx) принимает команду одной строкой через --command.
                var command = string.Join(" ", new[] { processPath }
                    .Concat(arguments)
                    .Select(ShellQuote));
                startInfo.ArgumentList.Add("--command");
                startInfo.ArgumentList.Add(command);
            }

            try
            {
                var process = Process.Start(startInfo);
                if(process is not null)
                    return true;
            }
            catch(System.ComponentModel.Win32Exception)
            {
                // Данный эмулятор терминала не установлен — проверяем следующий.
            }
        }

        return false;
    }

    /// <summary>
    /// Выводит полную карточку устройства.
    /// </summary>
    public static void Print(DeviceConsoleViewData data)
    {
        Console.WriteLine("============================================================");
        Console.WriteLine($"                  УСТРОЙСТВО ADL № {data.Number}");
        Console.WriteLine("============================================================");
        Console.WriteLine($"Тип устройства:       {data.Type}");
        Console.WriteLine($"Адрес:                {data.Address}:{data.Port}");
        Console.WriteLine($"Блок:                 {data.Block}");
        Console.WriteLine($"Каналы:               {data.Channels}");
        Console.WriteLine($"SID из объявления:    {data.SystemId}");
        Console.WriteLine($"UUID из объявления:   {data.Uuid}");
        Console.WriteLine($"Состояние:            {(data.Online ? "В реестре ADL" : "Неактивно")}");
        Console.WriteLine($"Последняя активность: {data.InactiveFor} назад");
        Console.WriteLine();
        Console.WriteLine("ПАРАМЕТРЫ, СЧИТАННЫЕ С УСТРОЙСТВА");
        Console.WriteLine("------------------------------------------------------------");

        if(!string.IsNullOrWhiteSpace(data.ReadError))
        {
            Console.WriteLine($"Не удалось прочитать параметры: {data.ReadError}");
            return;
        }

        WriteParameter("SID", data.Sid);
        WriteParameter("UUID", data.ReadUuid);
        WriteParameter("MAC", data.Mac);
        WriteParameter("IP", data.Ip);
        WriteParameter("Маска", data.Mask);
        WriteParameter("Шлюз", data.Gateway);
    }

    /// <summary>
    /// Выводит параметр устройства или отметку об отсутствующем значении.
    /// </summary>
    private static void WriteParameter(string name, string value)
    {
        Console.WriteLine($"{name,-8}: {(string.IsNullOrWhiteSpace(value) ? "не задан" : value)}");
    }

    /// <summary>
    /// Экранирует аргумент для командной строки Windows.
    /// </summary>
    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";

    /// <summary>
    /// Экранирует аргумент для команды, передаваемой GNOME Console.
    /// </summary>
    private static string ShellQuote(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
