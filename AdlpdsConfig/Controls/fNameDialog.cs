using Avalonia.Controls;

namespace AdlpdsConfig.Controls;

public sealed class fNameDialog : DialogWindow
{
    private readonly TextBox tbName;

    public string DeviceName => (tbName.Text ?? "").Trim();

    public fNameDialog(string currentName = "") : base("Имя устройства", 340)
    {
        tbName = AddText("Имя устройства:", currentName, maxLength: 32);
    }

    protected override async Task<bool> ValidateAsync()
    {
        if(DeviceName.Length == 0)
        {
            await Warn("Имя не может быть пустым.");
            return false;
        }
        return true;
    }
}
