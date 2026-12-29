using System.Text;
using Avalonia.Controls;

namespace AdlpdsConfig.Utils;

/// <summary>
/// Маски ввода для стандартных сетевых и идентификационных полей.
/// Форматирование не заменяет проверку корректности значений при сохранении.
/// </summary>
public static class InputMasks
{
    /// <summary>Ограничивает ввод IPv4 четырьмя октетами по три цифры.</summary>
    public static void AttachIpv4(TextBox textBox) =>
        AttachFormatter(textBox, NormalizeIpv4);

    /// <summary>Форматирует MAC-адрес как XX:XX:XX:XX:XX:XX.</summary>
    public static void AttachMac(TextBox textBox) =>
        AttachFormatter(textBox, NormalizeMac);

    /// <summary>Оставляет до восьми шестнадцатеричных символов в верхнем регистре.</summary>
    public static void AttachSid(TextBox textBox) =>
        AttachFormatter(textBox, value => NormalizeHex(value, 8));

    /// <summary>Форматирует UUID как XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX.</summary>
    public static void AttachUuid(TextBox textBox) =>
        AttachFormatter(textBox, NormalizeUuid);

    /// <summary>Оставляет цифры и автоматически вставляет разделители SN.</summary>
    public static void AttachSerialNumber(TextBox textBox) =>
        AttachFormatter(textBox, NormalizeSerialNumberDigits);

    /// <summary>Преобразует отображаемый SN в формат SN :NNN-NNNN-NNNNNN для БД и генератора UUID.</summary>
    public static string FormatSerialNumber(string? value)
    {
        string digits = new((value ?? string.Empty)
            .Where(ch => ch is >= '0' and <= '9')
            .Take(13)
            .ToArray());

        return digits.Length == 13
            ? $"SN :{digits[..3]}-{digits.Substring(3, 4)}-{digits.Substring(7, 6)}"
            : string.Empty;
    }

    private static void AttachFormatter(TextBox textBox, Func<string, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(textBox);

        bool updating = false;

        void ApplyMask()
        {
            if(updating)
                return;

            string source = textBox.Text ?? string.Empty;
            int caret = Math.Clamp(textBox.CaretIndex, 0, source.Length);
            string formatted = formatter(source);

            if(string.Equals(source, formatted, StringComparison.Ordinal))
                return;

            updating = true;
            try
            {
                textBox.Text = formatted;
                textBox.CaretIndex = Math.Min(formatter(source[..caret]).Length, formatted.Length);
            }
            finally
            {
                updating = false;
            }
        }

        textBox.TextChanged += (_, _) => ApplyMask();
        ApplyMask();
    }

    private static string NormalizeIpv4(string value)
    {
        var parts = new List<string>(4);
        var octet = new StringBuilder(3);
        bool trailingSeparator = false;

        foreach(char ch in value)
        {
            if(ch is >= '0' and <= '9')
            {
                if(octet.Length == 3)
                {
                    if(parts.Count >= 3)
                        break;

                    parts.Add(octet.ToString());
                    octet.Clear();
                }

                if(parts.Count < 4)
                {
                    octet.Append(ch);
                    trailingSeparator = false;
                }
            }
            else if(ch == '.' && octet.Length > 0 && parts.Count < 3)
            {
                parts.Add(octet.ToString());
                octet.Clear();
                trailingSeparator = true;
            }
        }

        if(octet.Length > 0 && parts.Count < 4)
            parts.Add(octet.ToString());

        string result = string.Join(".", parts);
        return trailingSeparator && parts.Count < 4 ? result + "." : result;
    }

    private static string NormalizeMac(string value)
    {
        string digits = NormalizeHex(value, 12);
        if(digits.Length <= 2)
            return digits;

        var parts = new List<string>(6);
        for(int i = 0; i < digits.Length; i += 2)
            parts.Add(digits.Substring(i, Math.Min(2, digits.Length - i)));

        return string.Join(":", parts);
    }

    private static string NormalizeHex(string value, int maxLength) =>
        new(value
            .Where(Uri.IsHexDigit)
            .Take(maxLength)
            .Select(char.ToUpperInvariant)
            .ToArray());

    private static string NormalizeSerialNumberDigits(string value)
    {
        string digits = new(value.Where(ch => ch is >= '0' and <= '9').Take(13).ToArray());
        if(digits.Length <= 3)
            return digits;

        if(digits.Length <= 7)
            return $"{digits[..3]}-{digits[3..]}";

        return $"{digits[..3]}-{digits.Substring(3, 4)}-{digits[7..]}";
    }

    private static string NormalizeUuid(string value)
    {
        string digits = NormalizeHex(value, 32);
        if(digits.Length == 0)
            return string.Empty;

        var result = new StringBuilder(36);
        for(int i = 0; i < digits.Length; i++)
        {
            if(i is 8 or 12 or 16 or 20)
                result.Append('-');

            result.Append(digits[i]);
        }

        return result.ToString();
    }
}
