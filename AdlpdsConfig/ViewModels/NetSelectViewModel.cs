using System.Collections.ObjectModel;
using System.Net.NetworkInformation;
using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.ViewModels;

/// <summary>Строка таблицы сетевых интерфейсов.</summary>
public sealed record NetInterfaceRow(string Index, string IP, string Mask, string Name, Network.NetworkInterface Iface);

/// <summary>Выбор сетевого интерфейса при первом запуске (если нет network.conf).</summary>
public sealed partial class NetSelectViewModel : InputDialogViewModelBase
{
    [ObservableProperty]
    private NetInterfaceRow? _selectedRow;

    public NetSelectViewModel(IDialogService dialogs) : base(dialogs) => LoadInterfaces();

    public override string Title => "Выбор сетевого интерфейса";

    protected override string ErrorCaption => "";

    public ObservableCollection<NetInterfaceRow> Rows { get; } = new();

    /// <summary>Выбранный интерфейс (после закрытия окна через OK).</summary>
    public Network.NetworkInterface? SelectedInterface => SelectedRow?.Iface;

    private void LoadInterfaces()
    {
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

            Rows.Add(new NetInterfaceRow((n++).ToString(), ip, mask, name, iface));
        }

        SelectedRow = Rows.FirstOrDefault();
    }

    protected override string? Validate() =>
        SelectedRow == null ? "Выберите сетевой интерфейс." : null;
}
