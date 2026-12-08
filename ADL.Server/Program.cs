using Adl.Server.Services.Network;
using ADL.Server.Authorization;
using ADL.Server.Components;
using ADL.Server.Endpoints;
using ADL.Server.Services;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence;
using AdlpLib.Persistence.Entities;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using System.Text;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 64 * 1024;
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(60);
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
});

builder.Configuration.AddJsonFile("database-settings.json", optional: true, reloadOnChange: false);

var dbProvider = builder.Configuration["Database:Provider"] ?? "SQLite";
var connectionString = builder.Configuration.GetConnectionString("Adl");
if (string.Equals(dbProvider, "MySQL", StringComparison.OrdinalIgnoreCase))
{
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("ConnectionStrings:Adl is required when Database:Provider=MySQL.");
    builder.Services.AddDbContextFactory<AdlpDbContext>(options =>
    {
        var csb = new MySqlConnector.MySqlConnectionStringBuilder(connectionString)
        {
            GuidFormat = MySqlConnector.MySqlGuidFormat.None
        };
        options.UseMySql(csb.ConnectionString,
            new MySqlServerVersion(new Version(8, 0, 36)),
            mysql => mysql.MigrationsAssembly(typeof(AdlpDbContext).Assembly.FullName));
    });
}
else
{
    var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "data");
    Directory.CreateDirectory(dataDirectory);
    connectionString ??= $"Data Source={Path.Combine(dataDirectory, "adl.db")};Foreign Keys=True";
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

builder.Services.AddSingleton<AdlRuntimeService>();

builder.Services.AddHostedService(provider => provider.GetRequiredService<AdlRuntimeService>());

builder.Services.AddHostedService<ConsoleCommandService>();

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

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AdlpDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();
    await AdlpDatabaseInitializer.ApplyPendingMigrationsAsync(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// HTTP-обработчики входа и выхода.
app.MapAuthenticationEndpoints();

// Blazor.
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

// API.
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
