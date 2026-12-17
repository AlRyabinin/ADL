using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using AdlpLib.Models.Devices.NetGate;

namespace AdlpdsConfig.Controls.Devices.NetGate;

/// <summary>Диалог редактирования свойств одного конвейера NetGate.</summary>
public sealed class ConveyorPropertiesForm : DialogWindow
{
    public NetGateConveyorCfg Conveyor { get; private set; }

    private static readonly string[] Protocols = { "нет", "sACN", "artnet", "dmx" };
    private static readonly string[] SourceSelectItems = { "0 — A", "1 — B", "2 — C" };
    private static readonly string[] SumTypeItems = { "0 — максимум", "1 — HTP", "2 — LTP" };

    private readonly ComboBox cbSourceAProtocol = Combo(Protocols), cbSourceBProtocol = Combo(Protocols),
        cbSourceCProtocol = Combo(Protocols), cbDestProtocol = Combo(Protocols),
        cbSourceSelect = Combo(SourceSelectItems), cbSumType = Combo(SumTypeItems);

    private readonly NumericUpDown udSourceAUniverse = Nud(0, 65535), udSourceBUniverse = Nud(0, 65535),
        udSourceCUniverse = Nud(0, 65535), udDestUniverse = Nud(0, 65535), udFrequency = Nud(0, 255),
        udSumBFrom = Nud(0, 65535), udSumBTo = Nud(0, 65535), udSumCFrom = Nud(0, 65535), udSumCTo = Nud(0, 65535);

    private readonly CheckBox chkRecordable = new() { Content = "Запись" };
    private readonly CheckBox chkTimeouted = new() { Content = "Таймаут" };
    private readonly CheckBox chkRdm = new() { Content = "RDM" };

    private static ComboBox Combo(string[] items) => new() { ItemsSource = items, MinWidth = 150 };

    private static NumericUpDown Nud(int min, int max) =>
        new() { Minimum = min, Maximum = max, Value = min, FormatString = "0", Width = 130 };

    public ConveyorPropertiesForm(NetGateConveyorCfg conveyor) : base($"Конвейер {conveyor?.Local}", 520)
    {
        Conveyor = conveyor ?? throw new ArgumentNullException(nameof(conveyor));

        AddHeading("Потоки");
        AddSource("Источник A", cbSourceAProtocol, udSourceAUniverse);
        AddSource("Источник B", cbSourceBProtocol, udSourceBUniverse);
        AddSource("Источник C", cbSourceCProtocol, udSourceCUniverse);
        AddSource("Приёмник", cbDestProtocol, udDestUniverse);

        AddHeading("Обработка и замена");
        AddRow("Выбор источника", cbSourceSelect);
        AddRow("Тип суммы", cbSumType);
        AddRow("Частота 0–255", udFrequency);
        AddRow("Опции", Row(chkRecordable, chkTimeouted, chkRdm));
        AddRow("Замена B: от/до", Row(udSumBFrom, new TextBlock { Text = "/", VerticalAlignment = VerticalAlignment.Center }, udSumBTo));
        AddRow("Замена C: от/до", Row(udSumCFrom, new TextBlock { Text = "/", VerticalAlignment = VerticalAlignment.Center }, udSumCTo));

        // Источники
        cbSourceAProtocol.SelectedItem = conveyor.SourceA?.Protocol ?? "нет";
        udSourceAUniverse.Value = Clamp(conveyor.SourceA?.Universe ?? 0, udSourceAUniverse);

        cbSourceBProtocol.SelectedItem = conveyor.SourceB?.Protocol ?? "нет";
        udSourceBUniverse.Value = Clamp(conveyor.SourceB?.Universe ?? 0, udSourceBUniverse);

        cbSourceCProtocol.SelectedItem = conveyor.SourceC?.Protocol ?? "нет";
        udSourceCUniverse.Value = Clamp(conveyor.SourceC?.Universe ?? 0, udSourceCUniverse);

        cbDestProtocol.SelectedItem = conveyor.Destination?.Protocol ?? "нет";
        udDestUniverse.Value = Clamp(conveyor.Destination?.Universe ?? 0, udDestUniverse);

        // Обработка
        cbSourceSelect.SelectedIndex = Math.Max(0, Math.Min(SourceSelectItems.Length - 1, conveyor.SourceSelect));
        cbSumType.SelectedIndex = Math.Max(0, Math.Min(SumTypeItems.Length - 1, conveyor.SumType));
        udFrequency.Value = Clamp(conveyor.Frequency, udFrequency);
        chkRecordable.IsChecked = conveyor.Recordable;
        chkTimeouted.IsChecked = conveyor.Timeouted;
        chkRdm.IsChecked = conveyor.RdmEnabled;
        udSumBFrom.Value = Clamp(conveyor.SumBFrom, udSumBFrom);
        udSumBTo.Value = Clamp(conveyor.SumBTo, udSumBTo);
        udSumCFrom.Value = Clamp(conveyor.SumCFrom, udSumCFrom);
        udSumCTo.Value = Clamp(conveyor.SumCTo, udSumCTo);
    }

    private static StackPanel Row(params Control[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        foreach(var i in items) p.Children.Add(i);
        return p;
    }

    private void AddSource(string label, ComboBox protocol, NumericUpDown universe) =>
        AddRow(label, Row(protocol, new TextBlock { Text = "universe", VerticalAlignment = VerticalAlignment.Center }, universe));

    private static decimal Clamp(int value, NumericUpDown ud) =>
        Math.Max(ud.Minimum, Math.Min(ud.Maximum, value));

    protected override Task<bool> ValidateAsync()
    {
        Conveyor.SourceA = new NetGateSourceCfg
        {
            Protocol = cbSourceAProtocol.SelectedItem?.ToString() ?? "нет",
            Universe = (int)(udSourceAUniverse.Value ?? 0)
        };
        Conveyor.SourceB = new NetGateSourceCfg
        {
            Protocol = cbSourceBProtocol.SelectedItem?.ToString() ?? "нет",
            Universe = (int)(udSourceBUniverse.Value ?? 0)
        };
        Conveyor.SourceC = new NetGateSourceCfg
        {
            Protocol = cbSourceCProtocol.SelectedItem?.ToString() ?? "нет",
            Universe = (int)(udSourceCUniverse.Value ?? 0)
        };
        Conveyor.Destination = new NetGateSourceCfg
        {
            Protocol = cbDestProtocol.SelectedItem?.ToString() ?? "нет",
            Universe = (int)(udDestUniverse.Value ?? 0)
        };

        Conveyor.SourceSelect = Math.Max(0, cbSourceSelect.SelectedIndex);
        Conveyor.SumType = Math.Max(0, cbSumType.SelectedIndex);
        Conveyor.Frequency = (int)(udFrequency.Value ?? 0);
        Conveyor.Recordable = chkRecordable.IsChecked == true;
        Conveyor.Timeouted = chkTimeouted.IsChecked == true;
        Conveyor.RdmEnabled = chkRdm.IsChecked == true;
        Conveyor.SumBFrom = (int)(udSumBFrom.Value ?? 0);
        Conveyor.SumBTo = (int)(udSumBTo.Value ?? 0);
        Conveyor.SumCFrom = (int)(udSumCFrom.Value ?? 0);
        Conveyor.SumCTo = (int)(udSumCTo.Value ?? 0);

        return Task.FromResult(true);
    }
}
