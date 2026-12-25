using System.Collections.ObjectModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using AdlpdsConfig.Infrastructure;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore;
using Microting.EntityFrameworkCore.MySql.Infrastructure;

namespace AdlpdsConfig.ViewModels;

/// <summary>
/// Настройки сетевого обнаружения ADL Server.
/// Формат и расположение файла совместимы с ADL.Server.Services.Network.NetworkSettingsStore.
/// </summary>
public sealed partial class NetworkSettingsViewModel : InputDialogViewModelBase
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;

    private int _selectedModeIndex;
    private NetworkInterfaceOption? _selectedNetworkInterface;
    private readonly ObservableCollection<MacAddressRangeRow> _macAddressRanges = new();
    private string? _macAddressRangesError;

    public NetworkSettingsViewModel(IDialogService dialogs) : base(dialogs)
    {
        _settingsPath = GetSettingsPath();
        LoadInterfaces();
        LoadSettings();
        _ = LoadMacAddressRangesAsync();
    }

    public override string Title => "Настройка сети";

    public ObservableCollection<NetworkInterfaceOption> Interfaces { get; } = new();

    /// <summary>0 — UDP, 1 — Ethernet Capture, 2 — оба механизма.</summary>
    public int SelectedModeIndex
    {
        get => _selectedModeIndex;
        set
        {
            if(SetProperty(ref _selectedModeIndex, value))
            {
                OnPropertyChanged(nameof(IsEthernetCaptureEnabled));
            }
        }
    }

    public NetworkInterfaceOption? SelectedNetworkInterface
    {
        get => _selectedNetworkInterface;
        set => SetProperty(ref _selectedNetworkInterface, value);
    }

    public bool IsEthernetCaptureEnabled => SelectedModeIndex != 0;

    public ObservableCollection<MacAddressRangeRow> MacAddressRanges => _macAddressRanges;

    public string? MacAddressRangesError
    {
        get => _macAddressRangesError;
        private set => SetProperty(ref _macAddressRangesError, value);
    }

    protected override string? Validate()
    {
        if(SelectedNetworkInterface == null)
            return "Выберите сетевой интерфейс ADL.";

        return null;
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task Save()
    {
        string? error = Validate();
        if(error != null)
        {
            await Dialogs.MessageAsync(error, "Настройка сети");
            return;
        }

        try
        {
            var settings = new NetworkSettingsDocument
            {
                InterfaceId = SelectedNetworkInterface!.Id,
                IPv4Address = SelectedNetworkInterface.IPv4Address,
                DiscoveryMode = SelectedModeIndex,
                DiscoveryInterface = IsEthernetCaptureEnabled
                    ? SelectedNetworkInterface!.Name
                    : null
            };

            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            string temporaryPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(temporaryPath,
                JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temporaryPath, _settingsPath, overwrite: true);

            Close(true);
        }
        catch(Exception ex)
        {
            await Dialogs.MessageAsync(
                $"Не удалось сохранить сетевые настройки:\n{ex.GetBaseException().Message}",
                "Ошибка");
        }
    }

    private async Task LoadMacAddressRangesAsync()
    {
        try
        {
            var config = AppConfigService.Load();
            var options = new DbContextOptionsBuilder<AdlpDbContext>();
            string connectionString = AppConfigService.BuildConnectionString(config);

            if(config.DatabaseType == DatabaseType.MySQL)
            {
                options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 4, 0)));
            }
            else
            {
                options.UseSqlite(connectionString);
            }

            await using var db = new AdlpDbContext(options.Options);
            var rows = await db.MacAddressRanges
                .AsNoTracking()
                .OrderBy(x => x.Id)
                .ToListAsync();

            _macAddressRanges.Clear();
            foreach(var row in rows)
            {
                _macAddressRanges.Add(new MacAddressRangeRow(
                    row.Id,
                    row.Name,
                    row.AssignmentType,
                    row.Prefix,
                    FormatMac(row.StartAddress),
                    FormatMac(row.EndAddress),
                    row.IsEnabled,
                    row.Description));
            }

            MacAddressRangesError = null;
        }
        catch(Exception ex)
        {
            MacAddressRangesError = $"Не удалось прочитать MacAddressRanges: {ex.GetBaseException().Message}";
        }
    }

    private static string FormatMac(long value)
    {
        string hex = value.ToString("X12");
        return string.Join(":", Enumerable.Range(0, 6)
            .Select(index => hex.Substring(index * 2, 2)));
    }

    private void LoadInterfaces()
    {
        foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()
                    .Where(x => x.OperationalStatus == OperationalStatus.Up &&
                                (x.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                                 x.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                                !IsExcludedAdapter(x)))
        {
            var ipv4 = adapter.GetIPProperties().UnicastAddresses
                .FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork &&
                                     !IPAddress.IsLoopback(x.Address));
            if(ipv4 == null)
                continue;

            Interfaces.Add(new NetworkInterfaceOption(
                adapter.Id,
                adapter.Name,
                $"{adapter.Name} — {ipv4.Address}",
                ipv4.Address.ToString()));
        }
    }

    private void LoadSettings()
    {
        NetworkSettingsDocument? settings = null;
        try
        {
            if(File.Exists(_settingsPath))
                settings = JsonSerializer.Deserialize<NetworkSettingsDocument>(
                    File.ReadAllText(_settingsPath), JsonOptions);
        }
        catch
        {
            // При повреждённом или несовместимом файле оставляем безопасные значения по умолчанию.
        }

        SelectedModeIndex = settings?.DiscoveryMode is >= 0 and <= 2
            ? settings.DiscoveryMode
            : 0;

        SelectedNetworkInterface =
            Interfaces.FirstOrDefault(x => x.Id == settings?.InterfaceId) ??
            Interfaces.FirstOrDefault(x => x.IPv4Address == settings?.IPv4Address) ??
            Interfaces.FirstOrDefault();

    }

    private static bool IsExcludedAdapter(NetworkInterface adapter)
    {
        string identity = $"{adapter.Name} {adapter.Description}";
        string[] excluded =
        {
            "BLUETOOTH", "PERSONAL AREA NETWORK", "WI-FI DIRECT", "WIFI DIRECT",
            "VPN", "TUNNEL", "WIREGUARD", "WINTUN", "OPENVPN", "PLANETVPN",
            "TAILSCALE", "ZEROTIER"
        };

        return excluded.Any(marker => identity.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    private static string GetSettingsPath()
    {
        string? configuredRoot = Environment.GetEnvironmentVariable("ADL_DATA_PATH");
        string root = !string.IsNullOrWhiteSpace(configuredRoot)
            ? Environment.ExpandEnvironmentVariables(configuredRoot.Trim())
            : OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ADL")
                : "/var/lib/adl";

        return Path.Combine(root, "Network", "networksettings.json");
    }

    private sealed class NetworkSettingsDocument
    {
        public string? InterfaceId { get; set; }
        public string? IPv4Address { get; set; }
        public int DiscoveryMode { get; set; }
        public string? DiscoveryInterface { get; set; }
    }
}

/// <summary>Сетевой интерфейс с доступным IPv4-адресом.</summary>
public sealed record NetworkInterfaceOption(string Id, string Name, string DisplayName, string IPv4Address);

/// <summary>Строка диапазона MAC из общей таблицы БД.</summary>
public sealed record MacAddressRangeRow(
    int Id,
    string Name,
    string AssignmentType,
    string Prefix,
    string StartAddress,
    string EndAddress,
    bool IsEnabled,
    string Description);
