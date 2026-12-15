using System;
using System.Security.Cryptography;
using System.Text;

namespace AdlpLib.Configuration.Application;

/// <summary>
/// Общие алгоритмы генерации идентификаторов ADL.
/// Реализация UUID повторяет алгоритм, уже использовавшийся в диалогах идентификации.
/// Генерация SID соответствует порядку байтов старого MySQL-триггера listSID.
/// </summary>
public static class DeviceIdentityGenerator
{
    /// <summary>
    /// Генерирует SID из трёх случайных байтов и двух контрольных HEX-символов MD5.
    /// Порядок соответствует старому триггеру: RANDOMSID + MD5SID.
    /// </summary>
    public static string GenerateSid()
    {
        string randomPart = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
        string checksum = Convert.ToHexString(
            MD5.HashData(Encoding.UTF8.GetBytes(randomPart)))[..2];

        return randomPart + checksum;
    }

    /// <summary>
    /// Генерирует детерминированный UUID версии 8 из SN и PKtaypeDevices.
    /// Первые 16 байт SHA-256 используются как основа UUID.
    /// </summary>
    public static string GenerateUuid(string sn, int deviceTypeId)
    {
        if(string.IsNullOrWhiteSpace(sn))
            throw new ArgumentException("SN не указан.", nameof(sn));

        if(deviceTypeId <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(deviceTypeId),
                "Идентификатор типа устройства должен быть положительным.");

        string source = $"{sn.Trim().ToUpperInvariant()}|{deviceTypeId}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(source));
        byte[] uuidBytes = hash[..16];

        // Сохраняем исходный алгоритм ADL, ранее использовавшийся в WinForms и ADL.Server.
        uuidBytes[7] = (byte)((uuidBytes[7] & 0x0F) | 0x80);
        uuidBytes[8] = (byte)((uuidBytes[8] & 0x3F) | 0x80);

        return new Guid(uuidBytes).ToString("D").ToUpperInvariant();
    }
}
