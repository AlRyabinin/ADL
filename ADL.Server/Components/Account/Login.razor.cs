using Microsoft.AspNetCore.Components;

namespace ADL.Server.Components.Account
{
    public partial class Login
    {
        [SupplyParameterFromQuery(Name = "error")]
        public string? Error { get; set; }

        [SupplyParameterFromQuery(Name = "loggedOut")]
        public string? LoggedOut { get; set; }

        [SupplyParameterFromQuery(Name = "returnUrl")]
        public string? ReturnUrl { get; set; }

        private string SafeReturnUrl =>
            !string.IsNullOrWhiteSpace(ReturnUrl) &&
            ReturnUrl.StartsWith("/") &&
            !ReturnUrl.StartsWith("//") &&
            !ReturnUrl.StartsWith("/\\")
                ? ReturnUrl
                : "/";
    }
}
