using System.Reflection;
using System.Text.Json;
using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>
/// Adds missing device parameter definitions from the embedded specification catalog.
/// Existing rows are preserved and are never overwritten by the seed data.
/// </summary>
public static class DeviceParameterCatalogSeeder
{
    private const string ResourceName =
        "AdlpLib.Persistence.SeedData.DeviceParametersSeed.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Inserts catalog entries that are not yet present in the database.
    /// </summary>
    /// <returns>The number of inserted parameter definitions.</returns>
    public static async Task<int> SeedAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        await using var stream = typeof(DeviceParameterCatalogSeeder)
            .Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Не найден встроенный справочник параметров устройств: {ResourceName}");

        var catalog = await JsonSerializer.DeserializeAsync<List<DeviceParameterEntity>>(
            stream,
            JsonOptions,
            cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                "Не удалось прочитать встроенный справочник параметров устройств.");

        foreach(var item in catalog)
        {
            if(item.Index < 0 ||
               string.IsNullOrWhiteSpace(item.DeviceType) ||
               string.IsNullOrWhiteSpace(item.DeviceCode) ||
               string.IsNullOrWhiteSpace(item.ObjectType) ||
               string.IsNullOrWhiteSpace(item.DataType) ||
               string.IsNullOrWhiteSpace(item.JsonName) ||
               string.IsNullOrWhiteSpace(item.Name))
            {
                throw new InvalidOperationException(
                    $"Некорректная запись справочника параметров: {item.DeviceCode}/{item.ObjectType}/{item.Index}.");
            }
        }

        var existingRows = await db.DeviceParameters
            .AsNoTracking()
            .Select(x => new
            {
                x.DeviceCode,
                x.ObjectType,
                x.Index
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var existingKeys = new HashSet<string>(
            existingRows.Select(x => MakeKey(x.DeviceCode, x.ObjectType, x.Index)),
            StringComparer.OrdinalIgnoreCase);

        var missing = catalog
            .Where(x => existingKeys.Add(MakeKey(x.DeviceCode, x.ObjectType, x.Index)))
            .ToList();

        if(missing.Count == 0)
            return 0;

        db.DeviceParameters.AddRange(missing);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return missing.Count;
    }

    private static string MakeKey(string deviceCode, string objectType, int index) =>
        $"{deviceCode.Trim()}\u001f{objectType.Trim()}\u001f{index}";
}
