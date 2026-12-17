using Avalonia.Controls;

namespace AdlpdsConfig.Controls.DevicesGroup;

public sealed class GroupNameDialog : DialogWindow
{
    private readonly TextBox _groupName;

    public string GroupName { get; private set; } = "";

    public GroupNameDialog(string initial = "") : base("Название группы", 360)
    {
        _groupName = AddText("Название:", initial ?? "");
    }

    protected override async Task<bool> ValidateAsync()
    {
        var v = _groupName.Text?.Trim();
        if(string.IsNullOrEmpty(v))
        {
            await Warn("Название не может быть пустым.", "Проверка");
            return false;
        }
        GroupName = v;
        return true;
    }
}
