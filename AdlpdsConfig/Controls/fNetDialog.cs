using System.Net;
using Avalonia.Controls;

namespace AdlpdsConfig.Controls;

public sealed class fNetDialog : DialogWindow
{
    private readonly TextBox tbIP;
    private readonly TextBox tbMask;
    private readonly TextBox tbGateway;

    public string IP => (tbIP.Text ?? "").Trim();
    public string Mask => (tbMask.Text ?? "").Trim();
    public string Gateway => (tbGateway.Text ?? "").Trim();

    public fNetDialog(string currentIP = "", string currentMask = "", string currentGateway = "")
        : base("Сетевые настройки", 340)
    {
        tbIP = AddText("IP-адрес:", currentIP);
        tbMask = AddText("Маска:", currentMask);
        tbGateway = AddText("Шлюз:", currentGateway);
    }

    private static bool IsValidIP(string s) =>
        IPAddress.TryParse(s, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;

    protected override async Task<bool> ValidateAsync()
    {
        if(!IsValidIP(IP)) { await Warn("Некорректный IP-адрес."); return false; }
        if(!IsValidIP(Mask)) { await Warn("Некорректная маска подсети."); return false; }
        if(Gateway.Length > 0 && !IsValidIP(Gateway)) { await Warn("Некорректный адрес шлюза."); return false; }
        return true;
    }
}
