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
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var existingByKey = existingRows.ToDictionary(
            x => MakeKey(x.DeviceCode, x.ObjectType, x.Index),
            StringComparer.OrdinalIgnoreCase);

        var inserted = 0;
        foreach(var item in catalog)
        {
            string key = MakeKey(item.DeviceCode, item.ObjectType, item.Index);
            if(existingByKey.TryGetValue(key, out var existing))
            {
                // Keep manually maintained parameter metadata, but synchronize the
                // catalog fields changed by this revision.
                existing.DeviceType = item.DeviceType;
                existing.CanGet = item.CanGet;
                existing.CanSet = item.CanSet;
                existing.Description = item.Description;
                continue;
            }

            db.DeviceParameters.Add(item);
            existingByKey.Add(key, item);
            inserted++;
        }

        if(inserted > 0 || db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return inserted;
    }

    private static string MakeKey(string deviceCode, string objectType, int index) =>
        $"{deviceCode.Trim()}\u001f{objectType.Trim()}\u001f{index}";
}
