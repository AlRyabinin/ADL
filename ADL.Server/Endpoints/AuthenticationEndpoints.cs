using System.Security.Claims;
using ADL.Server.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

namespace ADL.Server.Endpoints;

/// <summary>
/// HTTP-обработчики авторизации ADL Server.
/// </summary>
public static class AuthenticationEndpoints
{
    /// <summary>
    /// Регистрация обработчиков входа и выхода.
    /// </summary>
    public static void MapAuthenticationEndpoints(
        this WebApplication app)
    {
        app.MapPost("/account/login", LoginAsync)
            .AllowAnonymous();

        app.MapPost("/account/logout", LogoutAsync)
            .RequireAuthorization();
    }

    /// <summary>
    /// Проверка учётных данных и установка авторизационной cookie.
    /// </summary>
    private static async Task<IResult> LoginAsync(
        HttpContext context,
        UserService userService,
        IAntiforgery antiforgery)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch(AntiforgeryValidationException)
        {
            return Results.BadRequest("Ошибка проверки безопасности запроса.");
        }

        if(!context.Request.HasFormContentType)
            return Results.BadRequest();

        var form = await context.Request.ReadFormAsync(
            context.RequestAborted);

        var login = form["login"].ToString();
        var password = form["password"].ToString();
        var returnUrl = form["returnUrl"].ToString();

        var user = await userService.AuthenticateAsync(
            login,
            password,
            context.RequestAborted);

        if(user == null)
            return Results.Redirect("/login?error=1");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Login),
            new("FIO", user.FIO)
        };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);

        var principal = new ClaimsPrincipal(identity);

        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
            });

        // Не допускаем перенаправления на внешний сайт.
        if(!IsLocalUrl(returnUrl))
            returnUrl = "/";

        return Results.LocalRedirect(returnUrl);
    }

    /// <summary>
    /// Завершение пользовательской сессии.
    /// </summary>
    private static async Task<IResult> LogoutAsync(
        HttpContext context,
        IAntiforgery antiforgery)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch(AntiforgeryValidationException)
        {
            return Results.BadRequest("Ошибка проверки безопасности запроса.");
        }

        await context.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme);

        return Results.Redirect("/login?loggedOut=1");
    }

    /// <summary>
    /// Проверка локального адреса перенаправления.
    /// </summary>
    private static bool IsLocalUrl(string? url)
    {
        return !string.IsNullOrWhiteSpace(url) &&
               url.StartsWith("/", StringComparison.Ordinal) &&
               !url.StartsWith("//", StringComparison.Ordinal) &&
               !url.StartsWith("/\\", StringComparison.Ordinal);
    }
}