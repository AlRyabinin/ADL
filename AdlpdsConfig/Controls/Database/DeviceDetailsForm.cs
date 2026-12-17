using Avalonia.Controls;
using AdlpLib.LiveConfig;
using AdlpLib.Models.Devices;
using AdlpLib.Models.Devices.Exec;
using AdlpLib.Models.Devices.PU;
using AdlpdsConfig.Controls.Database;

namespace AdlpdsConfig.Controls;

/// <summary>
/// Окно детального просмотра конфигурации устройства.
/// Показывает общие сведения и списки сущностей на вкладках (только чтение).
/// </summary>
public sealed class DeviceDetailsForm : Window
{
    private readonly TabControl _tabs = new();
    private readonly DeviceDetailsViewModel _vm;

    public DeviceDetailsForm(DeviceConfigDtoBase cfg)
    {
        if(cfg == null) throw new ArgumentNullException(nameof(cfg));

        string typeCode = cfg switch
        {
            Dimmer220ConfigDto => "DIM220",
            DimmerCabinetConfigDto => "DIMCABINET",
            ExecConfigDto => "EXEC",
            PuColorConfigDto => "PU",
            _ => cfg.GetType().Name
        };

        _vm = DeviceDetailsViewModel.From(cfg, typeCode);

        Title = _vm.Title;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 900;
        Height = 560;
        MinWidth = 640;
        MinHeight = 400;

        BuildUi();
        Content = _tabs;
    }

    private void BuildUi()
    {
        // Вкладка «Общее» — всегда
        AddTab("Общее", GridOf(_vm.Common));

        // PU-вкладки
        if(_vm.PuChannels.Count > 0 || _vm.PuGroups.Count > 0 ||
           _vm.PuPictures.Count > 0 || _vm.PuButtons.Count > 0)
        {
            AddTab($"Каналы ({_vm.PuChannels.Count})", GridOf(_vm.PuChannels));
            AddTab($"Группы ({_vm.PuGroups.Count})", GridOf(_vm.PuGroups));
            AddTab($"Картины ({_vm.PuPictures.Count})", GridOf(_vm.PuPictures));
            AddTab($"Кнопки ({_vm.PuButtons.Count})", GridOf(_vm.PuButtons));
        }

        // EXEC-вкладки
        if(_vm.ExecChannels.Count > 0 || _vm.ExecStreams.Count > 0)
        {
            AddTab($"Каналы ({_vm.ExecChannels.Count})", GridOf(_vm.ExecChannels));
            AddTab($"Потоки ({_vm.ExecStreams.Count})", GridOf(_vm.ExecStreams));
        }
    }

    private void AddTab(string title, Control content) =>
        _tabs.Items.Add(new TabItem { Header = title, Content = content });

    /// <summary>
    /// Создаёт таблицу для списка ViewModel-объектов. Заголовки колонок берутся из
    /// <see cref="ViewHeaders"/> по типу элемента.
    /// </summary>
    private static DataGrid GridOf<T>(List<T> items)
    {
        var headers = ViewHeaders.Get<T>();
        var grid = new DataGrid
        {
            IsReadOnly = true,
            CanUserResizeColumns = true,
            CanUserSortColumns = true,
            AutoGenerateColumns = true,
            SelectionMode = DataGridSelectionMode.Extended,
            GridLinesVisibility = DataGridGridLinesVisibility.All,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            ItemsSource = items
        };

        grid.AutoGeneratingColumn += (_, e) =>
        {
            if(headers != null && headers.TryGetValue(e.PropertyName, out var header))
                e.Column.Header = header;
        };

        return grid;
    }
}
