using System.Net.NetworkInformation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;

namespace AdlpdsConfig.Controls;

/// <summary>Выбор сетевого интерфейса при первом запуске (если нет network.conf).</summary>
public sealed class fNetSelectDialog : DialogWindow
{
    private sealed record InterfaceRow(string Index, string IP, string Mask, string Name, Network.NetworkInterface Iface);

    private readonly DataGrid lvInterfaces;

    public Network.NetworkInterface? SelectedInterface { get; private set; }

    public fNetSelectDialog() : base("Выбор сетевого интерфейса", 520)
    {
        lvInterfaces = new DataGrid
        {
            Height = 220,
            IsReadOnly = true,
            AutoGenerateColumns = false,
            SelectionMode = DataGridSelectionMode.Single,
            GridLinesVisibility = DataGridGridLinesVisibility.All
        };
        lvInterfaces.Columns.Add(new DataGridTextColumn { Header = "#", Binding = new Binding("Index"), Width = new DataGridLength(40) });
        lvInterfaces.Columns.Add(new DataGridTextColumn { Header = "IP", Binding = new Binding("IP"), Width = new DataGridLength(130) });
        lvInterfaces.Columns.Add(new DataGridTextColumn { Header = "Маска", Binding = new Binding("Mask"), Width = new DataGridLength(130) });
        lvInterfaces.Columns.Add(new DataGridTextColumn { Header = "Имя", Binding = new Binding("Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        AddContent(lvInterfaces, 0);

        lvInterfaces.DoubleTapped += (_, _) =>
        {
            if(lvInterfaces.SelectedItem is InterfaceRow row)
            {
                SelectedInterface = row.Iface;
                Close(true);
            }
        };

        LoadInterfaces();
    }

    private void LoadInterfaces()
    {
        var rows = new List<InterfaceRow>();
        int n = 1;
        foreach(var iface in Network.NetworkSelector.getInterfaces())
        {
            var ip = iface.Address?.ToString() ?? "";
            var name = iface.Name;
            var mask = "";

            foreach(var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                var ua = ni.GetIPProperties().UnicastAddresses.FirstOrDefault(a =>
                    a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                    a.Address.ToString() == ip);
                if(ua == null) continue;

                if(name == ip || string.IsNullOrEmpty(name))
                    name = ni.Name;
                mask = ua.IPv4Mask?.ToString() ?? "";
                break;
            }
            rows.Add(new InterfaceRow((n++).ToString(), ip, mask, name, iface));
        }

        lvInterfaces.ItemsSource = rows;
        if(rows.Count > 0)
            lvInterfaces.SelectedIndex = 0;
    }

    protected override async Task<bool> ValidateAsync()
    {
        if(lvInterfaces.SelectedItem is not InterfaceRow row)
        {
            await Warn("Выберите сетевой интерфейс.", "");
            return false;
        }
        SelectedInterface = row.Iface;
        return true;
    }
}
