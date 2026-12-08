namespace ADL.Server.Components.Account;

/// <summary>
/// Перенаправляет неавторизованного пользователя на страницу входа.
/// </summary>
public partial class RedirectToLogin
{
    protected override void OnInitialized()
    {
        var relativeUrl =
            Navigation.ToBaseRelativePath(Navigation.Uri);

        var returnUrl = string.IsNullOrWhiteSpace(relativeUrl)
            ? "/"
            : "/" + relativeUrl;

        var loginUrl =
            "/login?returnUrl=" +
            Uri.EscapeDataString(returnUrl);

        Navigation.NavigateTo(loginUrl, forceLoad: true);
    }
}