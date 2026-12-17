using System.Net;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using AdlpdsConfig.Service;
using AdlpdsConfig.Utils;
using AdlpLib.Configuration.Application;
using AdlpLib.Core;
using AdlpLib.Models.Devices;

namespace AdlpdsConfig.Controls;

/// <summary>Мультикаст-настройки устройства: режим статусов, свой адрес группы и IGMP-подписки.</summary>
public sealed class fMulticastEditor : Window
{
    private readonly AdlpdsService _svc;
    private readonly Device _device;
    private readonly DeviceConfigRepository _repository;
    private readonly long? _deviceId;

    private readonly ComboBox _transport = new() { ItemsSource = new[] { "Broadcast (0)", "Multicast (1)" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _ownAddress = new() { FontFamily = new Avalonia.Media.FontFamily("Consolas, DejaVu Sans Mono, Liberation Mono, monospace") };
    private readonly TextBox _subscriptions = new()
    {
        AcceptsReturn = true,
        TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
        FontFamily = new Avalonia.Media.FontFamily("Consolas, DejaVu Sans Mono, Liberation Mono, monospace")
    };
    private readonly Button _read = new() { Content = "Прочитать" };
    private readonly Button _write = new() { Content = "Записать" };
    private readonly TextBlock _status = new() { Text = "Ожидание чтения", VerticalAlignment = VerticalAlignment.Center };

    private bool _busy;
    private bool _available = true;
    private bool _errorShown;
    private bool _closed;

    internal fMulticastEditor(AdlpdsService svc, Device device, DeviceConfigRepository repository, long? deviceId)
    {
        _svc = svc;
        _device = device;
        _repository = repository;
        _deviceId = deviceId;

        Title = $"Мультикаст — {device.Name}";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MinWidth = 520;
        MinHeight = 420;
        Width = 650;
        Height = 520;
        ShowInTaskbar = false;

        BuildInterface();

        Opened += (_, _) => ReadMulticast();
        Closed += (_, _) => _closed = true;
    }

    private string[] SubscriptionLines =>
        (_subscriptions.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.None);

    private void SetSubscriptionLines(IEnumerable<string> lines) =>
        _subscriptions.Text = string.Join(Environment.NewLine, lines);

    private void BuildInterface()
    {
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("190,*"), RowSpacing = 8 };
        top.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        top.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var l1 = new TextBlock { Text = "Режим статусов:", VerticalAlignment = VerticalAlignment.Center };
        var l2 = new TextBlock { Text = "Свой адрес группы:", VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_transport, 1);
        Grid.SetRow(l2, 1);
        Grid.SetRow(_ownAddress, 1);
        Grid.SetColumn(_ownAddress, 1);
        top.Children.Add(l1); top.Children.Add(_transport);
        top.Children.Add(l2); top.Children.Add(_ownAddress);

        var caption = new TextBlock { Text = "IGMP-подписки — до 32 IPv4-адресов, по одному на строку:", Margin = new Thickness(0, 10, 0, 4) };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(_read);
        buttons.Children.Add(_write);
        buttons.Children.Add(_status);

        _read.Click += (_, _) => ReadMulticast();
        _write.Click += async (_, _) => await WriteMulticastAsync();

        var panel = new DockPanel { Margin = new Thickness(12) };
        var header = new StackPanel();
        header.Children.Add(top);
        header.Children.Add(caption);
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(header);
        panel.Children.Add(buttons);
        panel.Children.Add(_subscriptions);
        Content = panel;
    }

    private void ReadMulticast()
    {
        if(!_available || _busy)
            return;

        if(_device.Endpoint == null)
        {
            MarkUnavailable("Устройство не подключено.");
            return;
        }

        SetBusy(true, "Чтение...");

        try
        {
            bool sent = _svc.ReadMulticast(_device, (ignoredDevice, cfg, ok) =>
            {
                // Ответ приходит из сетевого потока.
                Dispatcher.UIThread.Post(() =>
                {
                    if(_closed)
                        return;

                    if(!ok)
                    {
                        MarkUnavailable();
                        return;
                    }

                    _transport.SelectedIndex = cfg.Transport == 1 ? 1 : 0;
                    _ownAddress.Text = cfg.OwnAddress ?? "";
                    SetSubscriptionLines(cfg.Subscriptions);

                    _ = ApplyMatchingSubscriptionsAsync(cfg);

                    SetBusy(false, "Параметры прочитаны");
                });
            });

            if(!sent)
                MarkUnavailable("Не удалось отправить запрос чтения.");
        }
        catch(Exception ex)
        {
            MarkUnavailable(ex.Message);
        }
    }

    private async Task ApplyMatchingSubscriptionsAsync(AdlpdsService.MulticastSettings cfg)
    {
        try
        {
            var existing = cfg.Subscriptions
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToList();

            var matchingAddresses = _deviceId.HasValue
                ? await _repository.GetMatchingMulticastAddressesAsync(_deviceId.Value)
                : new List<string>();

            var merged = existing
                .Concat(matchingAddresses)
                .Where(x => !string.Equals(x, cfg.OwnAddress?.Trim(), StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if(merged.Count > AdlpdsService.MaxIgmpSlots)
            {
                throw new InvalidOperationException(
                    $"Найдено {merged.Count} подписок. " +
                    $"Устройство поддерживает максимум {AdlpdsService.MaxIgmpSlots}.");
            }

            int addedCount = merged.Count - existing.Distinct(StringComparer.OrdinalIgnoreCase).Count();

            cfg.Subscriptions = merged;

            if(_closed)
                return;

            SetSubscriptionLines(merged);

            SetBusy(false, addedCount > 0
                ? $"Найдено новых подписок: {addedCount}"
                : "Параметры прочитаны");
        }
        catch(Exception ex)
        {
            if(_closed)
                return;

            SetBusy(false, "Ошибка поиска подписок");
            await Dialogs.Message(this, $"Ошибка поиска мультикаст-подписок:\n{ex.Message}", Title ?? "");
        }
    }

    private async Task WriteMulticastAsync()
    {
        if(!_available || _busy)
            return;

        if(_device.Endpoint == null)
        {
            MarkUnavailable("Устройство не подключено.");
            return;
        }

        var cfg = await CollectSettingsAsync();
        if(cfg == null)
            return;

        SetBusy(true, "Запись...");

        try
        {
            var ownerId = await _repository.GetMulticastAddressOwnerAsync(cfg.OwnAddress, _deviceId ?? 0);

            if(ownerId.HasValue)
            {
                SetBusy(false, $"Multicast-адрес {cfg.OwnAddress} уже назначен устройству ID {ownerId.Value}");
                return;
            }

            _svc.WriteMulticast(_device, cfg);

            if(_deviceId.HasValue)
            {
                await _repository.SaveMulticastSettingsAsync(_deviceId.Value, cfg.OwnAddress, cfg.Subscriptions);
                SetBusy(false, "Настройки записаны и сохранены в БД");
            }
            else
            {
                SetBusy(false, "Настройки отправлены устройству. В БД не сохранены: устройство ещё не зарегистрировано.");
            }
        }
        catch(MulticastAddressInUseException ex)
        {
            SetBusy(false, "Multicast-адрес уже используется");

            string owner = ex.OwnerDeviceId.HasValue
                ? $"устройством ID {ex.OwnerDeviceId.Value}"
                : "другим устройством";

            await Dialogs.Message(this,
                $"Multicast-адрес {ex.Address} уже используется {owner}.\n\n" +
                "Настройки уже отправлены на устройство, но в БД не сохранены. " +
                "Укажите другой адрес и запишите настройки ещё раз.",
                Title ?? "");

            _ownAddress.Focus();
            _ownAddress.SelectAll();
        }
        catch(Exception ex)
        {
            SetBusy(false, "Ошибка записи или сохранения");
            await Dialogs.Message(this, $"Ошибка записи мультикаст-настроек:\n{ex.Message}", Title ?? "");
        }
    }

    private async Task<AdlpdsService.MulticastSettings?> CollectSettingsAsync()
    {
        var cfg = new AdlpdsService.MulticastSettings
        {
            Transport = (byte)(_transport.SelectedIndex == 1 ? 1 : 0)
        };

        string own = (_ownAddress.Text ?? "").Trim();

        if(own.Length > 0)
        {
            if(!IsMulticastAddress(own))
            {
                await Dialogs.Message(this, "Свой адрес должен быть IPv4-мультикастом (224.0.0.0–239.255.255.255).", Title ?? "");
                return null;
            }

            cfg.OwnAddress = own;
        }

        foreach(string line in SubscriptionLines)
        {
            string address = line.Trim();

            if(address.Length == 0)
                continue;

            if(!IsMulticastAddress(address))
            {
                await Dialogs.Message(this, $"Некорректный адрес подписки: {address}", Title ?? "");
                return null;
            }

            if(!cfg.Subscriptions.Contains(address))
                cfg.Subscriptions.Add(address);

            if(cfg.Subscriptions.Count > 32)
            {
                await Dialogs.Message(this, "Максимальное количество подписок — 32.", Title ?? "");
                return null;
            }
        }

        return cfg;
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;

        _read.IsEnabled = !busy && _available;
        _write.IsEnabled = !busy && _available;
        _transport.IsEnabled = !busy && _available;
        _ownAddress.IsEnabled = !busy && _available;
        _subscriptions.IsEnabled = !busy && _available;

        _status.Text = status;
    }

    private void MarkUnavailable(string? details = null)
    {
        _available = false;
        SetBusy(false, "Мультикаст недоступен");

        if(_errorShown)
            return;

        _errorShown = true;

        string message = "Мультикаст недоступен. Не удалось прочитать параметры устройства.";

        if(!string.IsNullOrWhiteSpace(details))
            message += Environment.NewLine + Environment.NewLine + details;

        _ = Dialogs.Message(this, message, Title ?? "");
    }

    private static bool IsMulticastAddress(string address)
    {
        if(!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
            return false;

        byte[] bytes = ip.GetAddressBytes();
        return bytes[0] >= 224 && bytes[0] <= 239;
    }
}
