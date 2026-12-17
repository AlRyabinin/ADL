using Avalonia.Controls;

namespace AdlpdsConfig.Controls;

public sealed class fUuidDialog : DialogWindow
{
    private readonly TextBox tbUuid;

    public string DeviceUuid => (tbUuid.Text ?? "").Trim();

    public fUuidDialog(string currentUuid = "") : base("UUID устройства", 420)
    {
        tbUuid = AddText("UUID:", currentUuid);
    }

    protected override async Task<bool> ValidateAsync()
    {
        if(!Guid.TryParse(DeviceUuid, out _))
        {
            await Warn("Некорректный формат UUID.");
            return false;
        }
        return true;
    }
}
