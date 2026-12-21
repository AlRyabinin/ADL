using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>Загружает каталог параметров из встроенных спецификаций в нормализованные таблицы.</summary>
public static class DeviceParameterCatalogSeeder
{
    private const string ResourceName = "AdlpLib.Persistence.SeedData.DeviceParametersSeed.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>Добавляет отсутствующие параметры, описания и связи, обновляя значения каталога.</summary>
    /// <returns>Количество добавленных связей типа устройства с параметром.</returns>
    public static async Task<int> SeedAsync(AdlpDbContext db, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        await using var stream = typeof(DeviceParameterCatalogSeeder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Не найден встроенный справочник параметров устройств: {ResourceName}");
        var catalog = await JsonSerializer.DeserializeAsync<List<DeviceParameterSeedRow>>(
            stream, JsonOptions, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Не удалось прочитать встроенный справочник параметров устройств.");

        ValidateCatalog(catalog);
        var groups = catalog.GroupBy(x => MakeParameterKey(x.ObjectType, x.Index), StringComparer.OrdinalIgnoreCase).ToList();
        foreach(var group in groups)
        {
            if(group.Select(x => x.DataType).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 ||
               group.Select(x => x.JsonName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            {
                var row = group.First();
                throw new InvalidOperationException($"У параметра {row.ObjectType}/{row.Index} расходятся DataType или JsonName.");
            }
        }

        var parameters = await db.DeviceParameters.ToListAsync(cancellationToken).ConfigureAwait(false);
        var parameterMap = parameters.ToDictionary(x => MakeParameterKey(x.ObjectType, x.Index), StringComparer.OrdinalIgnoreCase);
        var addedParameters = new List<DeviceParameterEntity>();
        foreach(var group in groups)
        {
            var sample = group.First();
            var displayName = group
                .Where(x => !string.Equals(x.Name, x.JsonName, StringComparison.OrdinalIgnoreCase))
                .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault() ?? sample.Name;
            var key = MakeParameterKey(sample.ObjectType, sample.Index);
            if(parameterMap.TryGetValue(key, out var existing))
            {
                existing.DataType = sample.DataType;
                existing.JsonName = sample.JsonName;
                existing.Name = displayName;
            }
            else
            {
                var entity = new DeviceParameterEntity
                {
                    Index = sample.Index, ObjectType = sample.ObjectType,
                    DataType = sample.DataType, JsonName = sample.JsonName, Name = displayName
                };
                addedParameters.Add(entity);
                parameterMap.Add(key, entity);
            }
        }

        if(addedParameters.Count > 0)
        {
            db.DeviceParameters.AddRange(addedParameters);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var descriptions = await db.DeviceParameterDescriptions.ToListAsync(cancellationToken).ConfigureAwait(false);
        var descriptionMap = descriptions.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        var currentLinks = await db.DeviceTypeParameters.ToListAsync(cancellationToken).ConfigureAwait(false);
        var linkMap = currentLinks.ToDictionary(x => MakeLinkKey(x.DeviceType, x.ParameterId), StringComparer.OrdinalIgnoreCase);
        int addedLinks = 0;

        foreach(var item in catalog)
        {
            var parameter = parameterMap[MakeParameterKey(item.ObjectType, item.Index)];
            var description = item.Description ?? string.Empty;
            var descriptionKey = CreateDescriptionKey(description);
            if(descriptionMap.TryGetValue(descriptionKey, out var descriptionEntity))
            {
                descriptionEntity.Description = description;
            }
            else
            {
                descriptionEntity = new DeviceParameterDescriptionEntity { Key = descriptionKey, Description = description };
                db.DeviceParameterDescriptions.Add(descriptionEntity);
                descriptionMap.Add(descriptionKey, descriptionEntity);
            }

            var linkKey = MakeLinkKey(item.DeviceType, parameter.Id);
            if(linkMap.TryGetValue(linkKey, out var link))
            {
                link.DescriptionKey = descriptionKey;
                link.CanGet = item.CanGet;
                link.CanSet = item.CanSet;
            }
            else
            {
                link = new DeviceTypeParameterEntity
                {
                    DeviceType = item.DeviceType, ParameterId = parameter.Id,
                    DescriptionKey = descriptionKey, CanGet = item.CanGet, CanSet = item.CanSet
                };
                db.DeviceTypeParameters.Add(link);
                linkMap.Add(linkKey, link);
                addedLinks++;
            }
        }

        if(db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return addedLinks;
    }

    /// <summary>Создаёт стабильный ключ SHA-256 по содержимому описания.</summary>
    public static string CreateDescriptionKey(string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(description))).ToLowerInvariant();
    }

    private static void ValidateCatalog(IEnumerable<DeviceParameterSeedRow> catalog)
    {
        foreach(var item in catalog)
        {
            if(item.Index < 0 || string.IsNullOrWhiteSpace(item.DeviceType) ||
               string.IsNullOrWhiteSpace(item.ObjectType) || string.IsNullOrWhiteSpace(item.DataType) ||
               string.IsNullOrWhiteSpace(item.JsonName) || string.IsNullOrWhiteSpace(item.Name))
                throw new InvalidOperationException($"Некорректная запись каталога: {item.DeviceType}/{item.ObjectType}/{item.Index}.");
            item.DeviceType = item.DeviceType.Trim();
            item.ObjectType = item.ObjectType.Trim().ToUpperInvariant();
            item.DataType = item.DataType.Trim();
            item.JsonName = item.JsonName.Trim();
            item.Name = item.Name.Trim();
            item.Description = item.Description?.Trim() ?? string.Empty;
        }

        var duplicate = catalog.GroupBy(
            x => $"{x.DeviceType.ToLowerInvariant()}\u001f{MakeParameterKey(x.ObjectType, x.Index)}",
            StringComparer.OrdinalIgnoreCase).FirstOrDefault(x => x.Count() > 1);
        if(duplicate != null)
        {
            var row = duplicate.First();
            throw new InvalidOperationException($"Параметр {row.ObjectType}/{row.Index} повторяется для '{row.DeviceType}'.");
        }
    }

    private static string MakeParameterKey(string objectType, int index) =>
        $"{objectType.Trim().ToUpperInvariant()}\u001f{index}";
    private static string MakeLinkKey(string deviceType, long parameterId) =>
        $"{deviceType.Trim().ToLowerInvariant()}\u001f{parameterId}";

    private sealed class DeviceParameterSeedRow
    {
        public int Index { get; set; }
        public string DeviceType { get; set; } = string.Empty;
        public string? DeviceCode { get; set; }
        public string ObjectType { get; set; } = "DEVICE";
        public bool? CanGet { get; set; }
        public bool? CanSet { get; set; }
        public string DataType { get; set; } = string.Empty;
        public string JsonName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
    }
}
