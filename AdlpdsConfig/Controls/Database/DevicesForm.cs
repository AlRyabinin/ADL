using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using AdlpLib.Configuration.Application;
using AdlpLib.Models.Devices;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Database;

/// <summary>
/// Окно со списком сохранённых устройств: просмотр, импорт из JSON,
/// экспорт в JSON и удаление.
/// </summary>
public sealed class DevicesForm : Window
{
    /// <summary>Строка таблицы: заголовок устройства + вычисляемое имя типа (вместо CellFormatting).</summary>
    private sealed class HeaderRow
    {
        public HeaderRow(DeviceHeader header) => Header = header;
        public DeviceHeader Header { get; }
        public long Id => Header.Id;
        public string ConfigTypeName => DisplayTypeName(Header.ConfigType);
        public string Mac => Header.Mac;
        public string Ip => Header.Ip;
        public string Mask => Header.Mask;
        public string Gateway => Header.Gateway;
        public int Block => Header.Block;
    }

    private readonly DataGrid _grid = new();
    private readonly Button _loadBtn = new() { Content = "Загрузить…", MinWidth = 110 };
    private readonly Button _saveBtn = new() { Content = "Сохранить…", MinWidth = 110 };
    private readonly Button _deleteBtn = new() { Content = "Удалить", MinWidth = 100 };
    private readonly Button _refreshBtn = new() { Content = "Обновить", MinWidth = 100 };
    private readonly Button _detailsBtn = new() { Content = "Открыть", MinWidth = 100 };
    private readonly Button _closeBtn = new() { Content = "Закрыть", MinWidth = 110 };
    private readonly TextBlock _countLabel = new() { Text = "Записей: 0", Foreground = Brushes.DimGray, VerticalAlignment = VerticalAlignment.Center };

    private readonly DeviceConfigRepository? _repo;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly FilePickerFileType[] JsonFileTypes =
    {
        new("JSON") { Patterns = new[] { "*.json" } },
        FilePickerFileTypes.All
    };

    public DevicesForm(DeviceConfigRepository? repo)
    {
        _repo = repo;

        Title = "Список устройств";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 840;
        Height = 500;
        MinWidth = 660;
        MinHeight = 380;
        ShowInTaskbar = false;

        BuildUi();
        Opened += async (_, _) => await LoadDataAsync();
    }

    // =====================================================================
    //  UI
    // =====================================================================

    private void BuildUi()
    {
        var top = new WrapPanel { Margin = new Thickness(8, 8, 8, 4) };
        foreach(var b in new[] { _detailsBtn, _loadBtn, _saveBtn, _deleteBtn, _refreshBtn })
        {
            b.Margin = new Thickness(4, 2);
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            top.Children.Add(b);
        }

        _loadBtn.Click += async (_, _) => await ImportFromJsonAsync();
        _saveBtn.Click += async (_, _) => await ExportSelectedToJsonAsync();
        _deleteBtn.Click += async (_, _) => await DeleteSelectedAsync();
        _refreshBtn.Click += async (_, _) => await LoadDataAsync();
        _detailsBtn.Click += async (_, _) => await OpenDetailsAsync();
        _closeBtn.Click += (_, _) => Close();

        _grid.IsReadOnly = true;
        _grid.AutoGenerateColumns = false;
        _grid.SelectionMode = DataGridSelectionMode.Single;
        _grid.GridLinesVisibility = DataGridGridLinesVisibility.All;
        _grid.HeadersVisibility = DataGridHeadersVisibility.Column;
        _grid.Margin = new Thickness(8, 0);
        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _grid.DoubleTapped += async (_, e) =>
        {
            if(e.Source is Visual v && v.GetSelfAndVisualAncestors().OfType<DataGridRow>().Any())
                await OpenDetailsAsync();
        };

        void Col(string header, string path, double starWeight) =>
            _grid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path),
                Width = new DataGridLength(starWeight, DataGridLengthUnitType.Star)
            });
        Col("Id", nameof(HeaderRow.Id), 8);
        Col("Тип", nameof(HeaderRow.ConfigTypeName), 12);
        Col("MAC-адрес", nameof(HeaderRow.Mac), 26);
        Col("IP-адрес", nameof(HeaderRow.Ip), 20);
        Col("Маска", nameof(HeaderRow.Mask), 18);
        Col("Шлюз", nameof(HeaderRow.Gateway), 18);
        Col("Блок", nameof(HeaderRow.Block), 8);

        var bottom = new DockPanel { Margin = new Thickness(12, 8) };
        DockPanel.SetDock(_closeBtn, Dock.Right);
        _closeBtn.HorizontalContentAlignment = HorizontalAlignment.Center;
        bottom.Children.Add(_closeBtn);
        bottom.Children.Add(_countLabel);

        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(_grid);
        Content = root;
    }

    private void SetBusy(bool busy)
    {
        Cursor = busy ? new Cursor(StandardCursorType.Wait) : null;
        _loadBtn.IsEnabled = !busy && _repo != null;
        _refreshBtn.IsEnabled = !busy && _repo != null;
        bool selected = _grid.SelectedItem is HeaderRow;
        _detailsBtn.IsEnabled = !busy && _repo != null && selected;
        _saveBtn.IsEnabled = !busy && _repo != null && selected;
        _deleteBtn.IsEnabled = !busy && _repo != null && selected;
    }

    private void UpdateButtons()
    {
        bool hasRepo = _repo != null;
        bool hasSelect = _grid.SelectedItem is HeaderRow;

        _detailsBtn.IsEnabled = hasRepo && hasSelect;
        _loadBtn.IsEnabled = hasRepo;
        _saveBtn.IsEnabled = hasRepo && hasSelect;
        _deleteBtn.IsEnabled = hasRepo && hasSelect;
        _refreshBtn.IsEnabled = hasRepo;
    }

    internal static string DisplayTypeName(string configType) =>
        configType switch
        {
            "EXEC" => "IKB",
            "DIM220" => "DIM220",
            "DIMCABINET" => "Dimmer cabinet",
            "PU" => "PU",
            _ => configType
        };

    // =====================================================================
    //  ЗАГРУЗКА СПИСКА
    // =====================================================================

    private async Task LoadDataAsync()
    {
        if(_repo == null)
        {
            _grid.ItemsSource = null;
            _countLabel.Foreground = Brushes.Firebrick;
            _countLabel.Text = "Нет подключения к БД";
            UpdateButtons();
            return;
        }

        SetBusy(true);
        try
        {
            var headers = await _repo.GetAllHeadersAsync();
            _grid.ItemsSource = headers.Select(h => new HeaderRow(h)).ToList();
            _countLabel.Foreground = Brushes.DimGray;
            _countLabel.Text = $"Записей: {headers.Count}";
        }
        catch(Exception ex)
        {
            _grid.ItemsSource = null;
            _countLabel.Foreground = Brushes.Firebrick;
            _countLabel.Text = "Ошибка загрузки";
            await Dialogs.Message(this, $"Не удалось загрузить список устройств:\n{ex.Message}", "Ошибка");
        }
        finally
        {
            SetBusy(false);
            UpdateButtons();
        }
    }

    // =====================================================================
    //  ИМПОРТ ИЗ JSON
    // =====================================================================

    private async Task ImportFromJsonAsync()
    {
        if(_repo == null) return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Импорт конфигураций устройств",
            AllowMultiple = true,
            FileTypeFilter = JsonFileTypes
        });
        if(files.Count == 0) return;

        int added = 0, updated = 0, failed = 0;
        var errors = new StringBuilder();

        SetBusy(true);
        try
        {
            foreach(var file in files)
            {
                try
                {
                    string json;
                    await using(var stream = await file.OpenReadAsync())
                    using(var reader = new StreamReader(stream))
                        json = await reader.ReadToEndAsync();

                    var cfg = JsonSerializer.Deserialize<DeviceConfigDtoBase>(json, JsonOptions)
                              ?? throw new InvalidOperationException("Не удалось разобрать конфигурацию.");

                    long? existingId = null;

                    // 1. Основной поиск по новому ключу listUUID.
                    if(!string.IsNullOrWhiteSpace(cfg.PkListUuid))
                    {
                        existingId = await _repo.FindDeviceIdByListUuidAndBlockAsync(cfg.PkListUuid, cfg.Block);
                    }

                    // 2. Для старых JSON без PkListUuid ищем по MAC, типу и блоку.
                    if(!existingId.HasValue && !string.IsNullOrWhiteSpace(cfg.Mac))
                    {
                        string configType = DeviceConfigRepository.ConfigTypeOf(cfg);

                        var matches = (await _repo.GetAllHeadersAsync())
                            .Where(x =>
                                x.Block == cfg.Block &&
                                string.Equals(x.ConfigType, configType, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(x.Mac, cfg.Mac.Trim(), StringComparison.OrdinalIgnoreCase))
                            .Take(2)
                            .ToList();

                        if(matches.Count > 1)
                        {
                            throw new InvalidOperationException(
                                $"Найдено несколько устройств с MAC {cfg.Mac}, " +
                                $"типом {configType} и блоком {cfg.Block}.");
                        }

                        if(matches.Count == 1)
                            existingId = matches[0].Id;
                    }

                    bool isUpdate = existingId.HasValue;

                    if(isUpdate)
                    {
                        cfg.Id = existingId!.Value;

                        // Сохраняем уже назначенные ключи, если их нет в JSON.
                        var currentConfig = await _repo.LoadAsync(existingId.Value);

                        if(currentConfig != null)
                        {
                            if(string.IsNullOrWhiteSpace(cfg.PkListUuid))
                                cfg.PkListUuid = currentConfig.PkListUuid;

                            if(string.IsNullOrWhiteSpace(cfg.PkListSid))
                                cfg.PkListSid = currentConfig.PkListSid;
                        }
                    }

                    await _repo.SaveAsync(cfg);

                    if(isUpdate)
                        updated++;
                    else
                        added++;
                }
                catch(Exception ex)
                {
                    failed++;
                    errors.AppendLine($"• {file.Name}: {ex.Message}");
                }
            }
        }
        finally
        {
            SetBusy(false);
        }

        await LoadDataAsync();

        var summary = new StringBuilder();
        summary.AppendLine("Импорт завершён.");
        summary.AppendLine();
        summary.AppendLine($"Добавлено:  {added}");
        summary.AppendLine($"Обновлено:  {updated}");
        summary.AppendLine($"С ошибками: {failed}");

        if(failed > 0)
        {
            summary.AppendLine();
            summary.AppendLine("Детали ошибок:");
            summary.Append(errors);
        }

        await Dialogs.Message(this, summary.ToString(), "Импорт конфигураций");
    }

    private async Task OpenDetailsAsync()
    {
        if(_repo == null) return;
        if(_grid.SelectedItem is not HeaderRow row) return;

        DeviceConfigDtoBase? cfg;
        SetBusy(true);
        try
        {
            cfg = await _repo.LoadAsync(row.Id);
        }
        catch(Exception ex)
        {
            await Dialogs.Message(this, $"Не удалось прочитать конфигурацию:\n{ex.Message}", "Ошибка");
            return;
        }
        finally
        {
            SetBusy(false);
        }

        if(cfg == null)
        {
            await Dialogs.Message(this, "Устройство не найдено в БД.", "Ошибка");
            return;
        }

        await new DeviceDetailsForm(cfg).ShowDialog(this);
    }

    private async Task ExportSelectedToJsonAsync()
    {
        if(_repo == null) return;
        if(_grid.SelectedItem is not HeaderRow row) return;

        DeviceConfigDtoBase? cfg;
        SetBusy(true);
        try
        {
            cfg = await _repo.LoadAsync(row.Id);
        }
        catch(Exception ex)
        {
            await Dialogs.Message(this, $"Не удалось прочитать конфигурацию из БД:\n{ex.Message}", "Ошибка");
            return;
        }
        finally
        {
            SetBusy(false);
        }

        if(cfg == null)
        {
            await Dialogs.Message(this, "Устройство не найдено в БД.", "Ошибка");
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить конфигурацию",
            DefaultExtension = "json",
            SuggestedFileName = $"Config_{cfg.GetType().Name.Replace("ConfigDto", "")}_{DateTime.Now:yyyyMMdd_HHmmss}.json",
            FileTypeChoices = JsonFileTypes
        });
        if(file == null) return;

        try
        {
            var json = JsonSerializer.Serialize<DeviceConfigDtoBase>(cfg, JsonOptions);
            await using(var stream = await file.OpenWriteAsync())
            {
                stream.SetLength(0);
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                await writer.WriteAsync(json);
            }

            await Dialogs.Message(this, $"Конфигурация сохранена:\n{file.Path.LocalPath}", "Экспорт");
        }
        catch(Exception ex)
        {
            await Dialogs.Message(this, $"Не удалось сохранить файл:\n{ex.Message}", "Ошибка");
        }
    }

    private async Task DeleteSelectedAsync()
    {
        if(_repo == null) return;
        if(_grid.SelectedItem is not HeaderRow row) return;

        bool confirm = await Dialogs.Confirm(this,
            $"Удалить устройство?\n\n" +
            $"Тип: {row.Header.ConfigType}\n" +
            $"MAC: {row.Mac}\n" +
            $"IP:  {row.Ip}\n\n" +
            "Все связанные каналы, группы, картины, кнопки и потоки будут удалены.",
            "Удаление");
        if(!confirm) return;

        SetBusy(true);
        try
        {
            await _repo.DeleteAsync(row.Id);
        }
        catch(Exception ex)
        {
            await Dialogs.Message(this, $"Не удалось удалить устройство:\n{ex.Message}", "Ошибка");
            return;
        }
        finally
        {
            SetBusy(false);
        }

        await LoadDataAsync();
    }
}
