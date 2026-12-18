using System.Net;
using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdlpdsConfig.ViewModels;

/// <summary>Ввод IP-адреса, маски и шлюза.</summary>
public sealed partial class NetDialogViewModel : InputDialogViewModelBase
{
    [ObservableProperty]
    private string _ipText;

    [ObservableProperty]
    private string _maskText;

    [ObservableProperty]
    private string _gatewayText;

    public NetDialogViewModel(IDialogService dialogs, string currentIp = "", string currentMask = "",
        string currentGateway = "") : base(dialogs)
    {
        _ipText = currentIp;
        _maskText = currentMask;
        _gatewayText = currentGateway;
    }

    public override string Title => "Сетевые настройки";

    public string IP => (IpText ?? "").Trim();
    public string Mask => (MaskText ?? "").Trim();
    public string Gateway => (GatewayText ?? "").Trim();

    private static bool IsValidIP(string s) =>
        IPAddress.TryParse(s, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;

    protected override string? Validate()
    {
        if(!IsValidIP(IP)) return "Некорректный IP-адрес.";
        if(!IsValidIP(Mask)) return "Некорректная маска подсети.";
        if(Gateway.Length > 0 && !IsValidIP(Gateway)) return "Некорректный адрес шлюза.";
        return null;
    }
}
