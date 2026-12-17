using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AdlpLib.Configuration.Application;
using AdlpLib.Persistence.Entities;
using AdlpdsConfig.Utils;

namespace AdlpdsConfig.Controls.Devices;

/// <summary>
/// Управление справочником listSID.
/// PKlistSID генерируется существующим BEFORE INSERT-триггером MySQL.
/// </summary>
public sealed class ListSidManagerForm : Window
{
    private readonly DeviceConfigRepository _repository;
    private readonly DataGrid _gridSids = new();
    private readonly TextBox _txtNameObjSid = new() { MaxLength = 64 };
    private readonly TextBox _txtComment = new() { MaxLength = 255 };
    private readonly Button _btnCreate = new() { Content = "Создать SID", MinWidth = 120 };
    private readonly Button _btnRefresh = new() { Content = "Обновить", MinWidth = 100 };
    private readonly Button _btnClose = new() { Content = "Закрыть", MinWidth = 100 };
    private readonly TextBlock _lblCount = new() { Text = "Записей: 0", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _lblStatus = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.DimGray };

    private bool _loading;

    /// <summary>Ключ последней созданной записи. Можно использовать для выбора в ComboBox.</summary>
    public string? CreatedPkListSid { get; private set; }

    public ListSidManagerForm(DeviceConfigRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));

        Title = "Справочник SID";
        Width = 1000;
        Height = 560;
        MinWidth = 820;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        BuildLayout();
        Opened += async (_, _) => await ReloadAsync();
    }

    private void BuildLayout()
    {
        _gridSids.IsReadOnly = true;
        _gridSids.AutoGenerateColumns = false;
        _gridSids.SelectionMode = DataGridSelectionMode.Single;
        _gridSids.GridLinesVisibility = DataGridGridLinesVisibility.All;
        _gridSids.Margin = new Thickness(12, 12, 12, 6);
        void Col(string header, string path, double width = 0) => _gridSids.Columns.Add(new DataGridTextColumn
        {
            Header = header,
            Binding = new Binding(path),
            Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        Col("PKlistSID", nameof(ListSidEntity.PkListSid), 220);
        Col("Название объекта", nameof(ListSidEntity.NameObjSid));
        Col("Комментарий", nameof(ListSidEntity.Comment));
        Col("Пользователь", nameof(ListSidEntity.RegWebUser), 130);
        Col("Дата", nameof(ListSidEntity.DateRec), 160);

        // Группа «Создать собственный SID»
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*"), RowSpacing = 8, ColumnSpacing = 8 };
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var l1 = new TextBlock { Text = "Название объекта", VerticalAlignment = VerticalAlignment.Center };
        var l2 = new TextBlock { Text = "Комментарий", VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(l2, 1);
        Grid.SetColumn(_txtNameObjSid, 1);
        Grid.SetRow(_txtComment, 1);
        Grid.SetColumn(_txtComment, 1);
        Grid.SetRow(_btnCreate, 2);
        Grid.SetColumn(_btnCreate, 1);
        _btnCreate.HorizontalAlignment = HorizontalAlignment.Left;
        form.Children.Add(l1); form.Children.Add(_txtNameObjSid);
        form.Children.Add(l2); form.Children.Add(_txtComment);
        form.Children.Add(_btnCreate);

        var group = new Border
        {
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(12),
            Margin = new Thickness(12, 6),
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { new TextBlock { Text = "Создать собственный SID", FontWeight = FontWeight.SemiBold }, form }
            }
        };

        var bottom = new DockPanel { Margin = new Thickness(12, 6, 12, 12) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        right.Children.Add(_btnRefresh);
        right.Children.Add(_btnClose);
        DockPanel.SetDock(right, Dock.Right);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        left.Children.Add(_lblCount);
        left.Children.Add(_lblStatus);
        bottom.Children.Add(right);
        bottom.Children.Add(left);

        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(group, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(group);
        root.Children.Add(_gridSids);
        Content = root;

        _btnCreate.Click += async (_, _) => await CreateAsync();
        _btnRefresh.Click += async (_, _) => await ReloadAsync(CreatedPkListSid);
        _btnClose.Click += (_, _) => Close(true);
    }

    private void SetBusy(bool busy)
    {
        Cursor = busy ? new Cursor(StandardCursorType.Wait) : null;
        _btnRefresh.IsEnabled = !busy;
        _btnCreate.IsEnabled = !busy;
    }

    private async Task ReloadAsync(string? selectKey = null)
    {
        try
        {
            _loading = true;
            SetBusy(true);

            var records = await _repository.GetListSidsAsync();
            _gridSids.ItemsSource = records;

            if(!string.IsNullOrWhiteSpace(selectKey))
            {
                var item = records.FirstOrDefault(x =>
                    string.Equals(x.PkListSid, selectKey, StringComparison.OrdinalIgnoreCase));
                if(item != null)
                {
                    _gridSids.SelectedItem = item;
                    _gridSids.ScrollIntoView(item, null);
                }
            }

            _lblCount.Text = $"Записей: {records.Count}";
            _lblStatus.Text = "Справочник загружен.";
        }
        catch(Exception ex)
        {
            _lblStatus.Text = "Не удалось загрузить справочник.";
            await Dialogs.Message(this, "Не удалось загрузить список SID:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            _loading = false;
            SetBusy(false);
        }
    }

    private async Task CreateAsync()
    {
        if(_loading)
            return;

        string name = (_txtNameObjSid.Text ?? "").Trim();
        string comment = (_txtComment.Text ?? "").Trim();

        if(string.IsNullOrWhiteSpace(name))
        {
            await Dialogs.Message(this, "Укажите название NameObjSID.", "Проверка данных");
            _txtNameObjSid.Focus();
            return;
        }
        if(name.Length > 64)
        {
            await Dialogs.Message(this, "NameObjSID не должен превышать 64 символа.", "Проверка данных");
            _txtNameObjSid.Focus();
            return;
        }
        if(string.IsNullOrWhiteSpace(comment))
        {
            await Dialogs.Message(this, "Укажите комментарий.", "Проверка данных");
            _txtComment.Focus();
            return;
        }
        if(comment.Length > 255)
        {
            await Dialogs.Message(this, "Комментарий не должен превышать 255 символов.", "Проверка данных");
            _txtComment.Focus();
            return;
        }

        try
        {
            SetBusy(true);
            _lblStatus.Text = "Создание записи…";

            // PKlistSID и regWebUser/DateRec создаются существующими механизмами БД.
            var created = await _repository.CreateListSidAsync(name, comment);
            CreatedPkListSid = created.PkListSid;

            _txtNameObjSid.Text = "";
            _txtComment.Text = "";

            await ReloadAsync(CreatedPkListSid);
            _lblStatus.Text = $"Создан SID: {CreatedPkListSid}";
            _txtNameObjSid.Focus();
        }
        catch(Exception ex)
        {
            _lblStatus.Text = "Ошибка создания SID.";
            await Dialogs.Message(this, "Не удалось создать запись SID:\r\n" + ex.GetBaseException().Message, "Ошибка");
        }
        finally
        {
            SetBusy(false);
        }
    }
}
