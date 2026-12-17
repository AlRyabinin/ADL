using Avalonia.Controls;

namespace AdlpdsConfig.Controls;

public sealed class fMacDialog : DialogWindow
{
    private readonly TextBox tbMac;

    public string MacAddress => (tbMac.Text ?? "").Trim();

    public fMacDialog(string currentMac = "") : base("MAC-адрес", 340)
    {
        tbMac = AddText("MAC-адрес:", currentMac);
    }

    protected override async Task<bool> ValidateAsync()
    {
        var mac = MacAddress;
        if(mac.Length != 17 || mac.Split(':').Length != 6 ||
           !mac.Replace(":", "").All("0123456789ABCDEFabcdef".Contains))
        {
            await Warn("Некорректный MAC-адрес. Используйте формат AA:BB:CC:DD:EE:FF");
            return false;
        }
        return true;
    }
}
