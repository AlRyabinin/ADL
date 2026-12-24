using Adl.Server.Services.Network;
using ADL.Server.Authorization;
using ADL.Server.Components;
using ADL.Server.Endpoints;
using ADL.Server.Infrastructure;
using ADL.Server.Services;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence;
using AdlpLib.Persistence.Entities;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microting.EntityFrameworkCore.MySql.Infrastructure;
using MudBlazor.Services;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

if(DeviceConsoleViewer.TryRun(args))
    return;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var executableDirectory = AppContext.BaseDirectory;

var publishedServerDirectory = Path.Combine(
    executableDirectory,
    "Projects",
    "ADL.Server");

var contentRoot = Directory.Exists(publishedServerDirectory)
    ? publishedServerDirectory
    : Directory.GetCurrentDirectory();

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = contentRoot,
    WebRootPath = "wwwroot"
});

var dataPaths = AdlDataPaths.Create(
    builder.Environment.ContentRootPath,
    builder.Environment.EnvironmentName);

builder.Services.AddSingleton(dataPaths);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
if(builder.Environment.IsDevelopment())
    builder.Logging.AddDebug();

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 64 * 1024;
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(60);
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
});

if(!File.Exists(dataPaths.DatabaseSettingsFilePath))
{
    throw new FileNotFoundException(
        $"Не найден файл настроек БД. Создайте его на основе database-settings.example.json: {dataPaths.DatabaseSettingsFilePath}",
        dataPaths.DatabaseSettingsFilePath);
}

builder.Configuration.AddJsonFile(
    dataPaths.DatabaseSettingsFilePath,
    optional: false,
    reloadOnChange: false);

var dbProvider = builder.Configuration["Database:Provider"] ?? "MySQL";
var connectionString = builder.Configuration.GetConnectionString("Adl");
if(string.Equals(dbProvider, "MySQL", StringComparison.OrdinalIgnoreCase))
{
    if(string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("ConnectionStrings:Adl is required when Database:Provider=MySQL.");
    builder.Services.AddDbContextFactory<AdlpDbContext>(options =>
    {
        var csb = new MySqlConnector.MySqlConnectionStringBuilder(connectionString)
        {
            GuidFormat = MySqlConnector.MySqlGuidFormat.None
        };
        options.UseMySql(csb.ConnectionString,
            new MySqlServerVersion(new Version(8, 4, 0)),
            mysql => mysql.MigrationsAssembly(typeof(AdlpDbContext).Assembly.FullName));
    });
}
else
{
    var sqliteConnection = string.IsNullOrWhiteSpace(connectionString)
        ? new SqliteConnectionStringBuilder
        {
            DataSource = dataPaths.SqliteDatabaseFilePath,
            ForeignKeys = true
        }
        : new SqliteConnectionStringBuilder(connectionString);

    if(!string.Equals(sqliteConnection.DataSource, ":memory:", StringComparison.OrdinalIgnoreCase))
        sqliteConnection.DataSource = dataPaths.ResolvePath(sqliteConnection.DataSource);

    sqliteConnection.ForeignKeys = true;
    connectionString = sqliteConnection.ConnectionString;

    builder.Services.AddDbContextFactory<AdlpDbContext>(options =>
        options.UseSqlite(connectionString,
            sqlite => sqlite.MigrationsAssembly(typeof(AdlpDbContext).Assembly.FullName)));
}

var deviceConfigDatabaseType =
    string.Equals(dbProvider, "MySQL", StringComparison.OrdinalIgnoreCase)
        ? DatabaseType.MySQL
        : DatabaseType.SQLite;

builder.Services.AddScoped(_ =>
    new DeviceConfigRepository(connectionString!, deviceConfigDatabaseType));

builder.Services.AddScoped<DeviceConfigFileService>();

builder.Services.AddScoped<UserService>();

builder.Services.AddScoped<OverviewService>();

builder.Services.AddScoped<PermissionGate>();

builder.Services.AddScoped<IPasswordHasher<UserEntity>, PasswordHasher<UserEntity>>();

builder.Services.AddSingleton<NetworkInterfaceService>();

builder.Services.AddSingleton<NetworkSettingsStore>();

builder.Services.AddSingleton<L2DeviceDiscoveryService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<L2DeviceDiscoveryService>());

builder.Services.AddSingleton<AdlRuntimeService>();

builder.Services.AddHostedService(provider => provider.GetRequiredService<AdlRuntimeService>());

builder.Services.AddSingleton<ConsoleCommandService>();

builder.Services.AddHostedService(provider =>
    provider.GetRequiredService<ConsoleCommandService>());

builder.Services
    .AddAuthentication(
        CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "ADL.Server.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;

        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";

        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    foreach(var permission in AdlPermissions.All)
    {
        options.AddPolicy(permission.Code, policy =>
        {
            policy.RequireAuthenticatedUser();

            policy.AddRequirements(
                new PermissionRequirement(permission.Code));
        });
    }
});

builder.Services.AddCascadingAuthenticationState();

builder.Services.AddScoped<
    IAuthorizationHandler,
    PermissionAuthorizationHandler>();

builder.Services.AddAntiforgery();


var app = builder.Build();

var consoleService = app.Services
    .GetRequiredService<ConsoleCommandService>();

app.Lifetime.ApplicationStarted.Register(() =>
{
    var addresses = app.Services
        .GetRequiredService<IServer>()
        .Features
        .Get<IServerAddressesFeature>()?
        .Addresses;

    var serverAddresses = (addresses ?? Array.Empty<string>())
        .Select(address =>
        {
            var uri = new Uri(address);

            if(uri.Host == "0.0.0.0" ||
                uri.Host == "[::]" ||
                uri.Host == "::")
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address.ToString());
            }

            return new[] { address };
        })
        .SelectMany(x => x)
        .Distinct()
        .ToArray();

    consoleService.ServerAddresses = serverAddresses;
});
if(app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AdlpDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();
    await AdlpDatabaseInitializer.ApplyPendingMigrationsAsync(db);
}

if(!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

if(app.Configuration.GetValue<bool>("HttpsRedirection:Enabled"))
    app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapAuthenticationEndpoints();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.MapGet(
    "/health",
    () => Results.Ok(new { status = "ok", service = "ADL.Server" }));

app.MapGet(
    "/api/devices",
    (AdlRuntimeService runtime) => Results.Ok(runtime.GetDevices()))
    .RequireAuthorization(AdlPermissions.DevicesView);

await using(var scope = app.Services.CreateAsyncScope())
{
    var userService =
        scope.ServiceProvider.GetRequiredService<UserService>();

    var created = await userService.EnsureInitialAdminAsync();

    if(created)
    {
        app.Logger.LogWarning(
            "Initial administrator Admin was created.");
    }
}

app.Run();
