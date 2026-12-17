using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AdlpdsConfig.Controls;

/// <summary>
/// Предложение добавить в БД SID и UUID устройства, которых там нет.
/// Поля, уже имеющиеся в БД, показываются только для чтения.
/// </summary>
public sealed class fDeviceIdentityDialog : DialogWindow
{
    private static readonly Regex SidRegex = new("^[0-9A-F]{8}$", RegexOptions.Compiled);

    private readonly bool _sidInDb;
    private readonly bool _uuidInDb;
    private readonly bool _uuidUsable;
    private readonly int _deviceTypeId;

    private readonly TextBox tbSid, tbSidName, tbSidComment, tbUuid, tbSn;

    public string Sid => (tbSid.Text ?? "").Trim().ToUpperInvariant();
    public string SidName => (tbSidName.Text ?? "").Trim();
    public string SidComment => (tbSidComment.Text ?? "").Trim();
    public string Sn => (tbSn.Text ?? "").Trim();

    /// <summary>UUID в формате D (верхний регистр) или null, если не указан.</summary>
    public string? Uuid =>
        Guid.TryParse((tbUuid.Text ?? "").Trim(), out var g) ? g.ToString("D").ToUpperInvariant() : null;

    public fDeviceIdentityDialog(
        string deviceTitle,
        string? sid, bool sidInDb,
        string? uuid, bool uuidInDb, bool uuidUsable,
        string defaultSn,
        int deviceTypeId,
        string note) : base("Добавление в БД", 560)
    {
        _sidInDb = sidInDb;
        _uuidInDb = uuidInDb;
        _uuidUsable = uuidUsable;
        _deviceTypeId = deviceTypeId;

        OkButton.Content = "Добавить в БД";

        AddContent(new TextBlock { Text = $"Устройство {deviceTitle}: этих данных нет в БД. Добавить?", TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontWeight = Avalonia.Media.FontWeight.SemiBold }, 0);
        AddContent(new TextBlock { Text = note ?? "", TextWrapping = Avalonia.Media.TextWrapping.Wrap }, 1);

        // SID + кнопка генерации
        tbSid = new TextBox { MaxLength = 8, Text = sid ?? "", IsReadOnly = sidInDb };
        var genSid = new Button { Content = "Сгенерировать", IsEnabled = !sidInDb };
        genSid.Click += (_, _) => GenerateSid();
        AddRow(sidInDb ? "SID (есть в БД):" : "SID:", WithButton(tbSid, genSid));

        tbSidName = new TextBox { MaxLength = 64, Text = sid != null ? $"SID {sid}" : "", IsEnabled = !sidInDb };
        AddRow("Название SID:", tbSidName);

        tbSidComment = new TextBox { MaxLength = 64, Text = $"Добавлено с устройства {deviceTitle}", IsEnabled = !sidInDb };
        AddRow("Комментарий:", tbSidComment);

        // UUID + SN (скрываются, если UUID не поддерживается: SQLite или неизвестный тип)
        tbUuid = new TextBox { MaxLength = 36, Text = uuid ?? "", IsReadOnly = uuidInDb };
        var genUuid = new Button { Content = "Сгенерировать", IsEnabled = !uuidInDb };
        genUuid.Click += async (_, _) => await GenerateUuidAsync();
        var uuidEditor = WithButton(tbUuid, genUuid);
        var uuidLabel = AddRow(uuidInDb ? "UUID (есть в БД):" : "UUID:", uuidEditor);

        tbSn = new TextBox { MaxLength = 32, Text = defaultSn, IsEnabled = !uuidInDb };
        var snLabel = AddRow("SN:", tbSn);

        if(!uuidUsable)
        {
            uuidLabel.IsVisible = uuidEditor.IsVisible = false;
            snLabel.IsVisible = tbSn.IsVisible = false;
        }
    }

    private static Grid WithButton(TextBox box, Button button)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(button, 1);
        g.Children.Add(box);
        g.Children.Add(button);
        return g;
    }

    protected override async Task<bool> ValidateAsync()
    {
        string? error = GetValidationError();
        if(error != null)
        {
            await Warn(error, Title ?? "");
            return false;
        }
        return true;
    }

    private string? GetValidationError()
    {
        if(!_sidInDb)
        {
            if(!SidRegex.IsMatch(Sid))
                return "SID должен состоять из 8 шестнадцатеричных символов (0-9, A-F).";

            if(SidName.Length == 0)
                return "Укажите название SID.";
        }

        bool addUuid = _uuidUsable && !_uuidInDb && (tbUuid.Text ?? "").Trim().Length > 0;

        if(addUuid)
        {
            if(!Guid.TryParse((tbUuid.Text ?? "").Trim(), out _))
                return "UUID указан в неверном формате.";

            if(Sn.Length == 0)
                return "Укажите SN.";
        }

        if(_sidInDb && !addUuid)
            return "Нечего добавлять: укажите UUID.";

        return null;
    }

    private void GenerateSid()
    {
        string randomSid = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
        string md5Sid = Convert.ToHexString(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(randomSid)))[..2];

        tbSid.Text = md5Sid + randomSid;
        tbSidName.Text = $"SID {md5Sid + randomSid}";
    }

    private async Task GenerateUuidAsync()
    {
        string sn = Sn;

        if(!Regex.IsMatch(sn, @"^SN :\d{3}-\d{4}-\d{6}$"))
        {
            await Warn("Введите SN в формате SN :091-0191-006910.", Title ?? "");
            tbSn.Focus();
            return;
        }

        tbUuid.Text = GenerateUUID(sn, _deviceTypeId);
    }

    private static string GenerateUUID(string sn, int deviceTypeId)
    {
        string source = $"{sn.Trim().ToUpperInvariant()}|{deviceTypeId}";

        byte[] hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(source));

        byte[] uuidBytes = hash[..16];

        // UUID версии 8 (пользовательский алгоритм на SHA-256).
        uuidBytes[7] = (byte)((uuidBytes[7] & 0x0F) | 0x80);
        uuidBytes[8] = (byte)((uuidBytes[8] & 0x3F) | 0x80);

        return new Guid(uuidBytes).ToString("D").ToUpperInvariant();
    }
}
