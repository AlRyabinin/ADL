using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>Загружает общий каталог параметров из спецификаций устройств.</summary>
public static class DeviceParameterCatalogSeeder
{
    private const string ResourceName = "AdlpLib.Persistence.SeedData.DeviceParametersSeed.json";
    private static readonly string[] DeviceTypes =
    {
        "dc96", "dim220", "ikb", "pixelgate", "mobigate",
        "netgate", "netgate8", "pictgate", "pu24", "pu6"
    };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>Добавляет отсутствующие общие параметры и обновляет сведения из спецификаций.</summary>
    /// <returns>Количество добавленных параметров.</returns>
    public static async Task<int> SeedAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        await using var stream = typeof(DeviceParameterCatalogSeeder).Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Не найден встроенный справочник параметров устройств: {ResourceName}");

        var catalog = await JsonSerializer.DeserializeAsync<List<DeviceParameterSeedRow>>(
            stream, JsonOptions, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                "Не удалось прочитать встроенный справочник параметров устройств.");

        ValidateCatalog(catalog);

        var groups = catalog
            .GroupBy(x => MakeParameterKey(x.ObjectType, x.Index), StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach(var group in groups)
        {
            if(group.Select(x => x.DataType).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 ||
               group.Select(x => x.JsonName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            {
                var sample = group.First();
                throw new InvalidOperationException(
                    $"У параметра {sample.ObjectType}/{sample.Index} расходятся DataType или JsonName.");
            }
        }

        var entities = await db.DeviceParameters.ToListAsync(cancellationToken).ConfigureAwait(false);
        var parameterMap = entities.ToDictionary(
            x => MakeParameterKey(x.ObjectType, x.Index), StringComparer.OrdinalIgnoreCase);

        var descriptions = await db.DeviceParameterDescriptions.ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var descriptionMap = descriptions.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        int added = 0;

        foreach(var group in groups)
        {
            var sample = group.First();
            string description = BuildCommonDescription(group);
            string descriptionKey = CreateDescriptionKey(description);

            if(!descriptionMap.TryGetValue(descriptionKey, out var descriptionEntity))
            {
                descriptionEntity = new DeviceParameterDescriptionEntity
                {
                    Key = descriptionKey,
                    Description = description
                };
                db.DeviceParameterDescriptions.Add(descriptionEntity);
                descriptionMap.Add(descriptionKey, descriptionEntity);
            }
            else
            {
                descriptionEntity.Description = description;
            }

            string key = MakeParameterKey(sample.ObjectType, sample.Index);
            bool exists = parameterMap.TryGetValue(key, out var parameter);
            if(!exists)
            {
                parameter = new DeviceParameterEntity
                {
                    Index = sample.Index,
                    ObjectType = sample.ObjectType
                };
                db.DeviceParameters.Add(parameter);
                parameterMap.Add(key, parameter);
                added++;
            }

            parameter!.DataType = sample.DataType;
            parameter.JsonName = sample.JsonName;
            parameter.Name = SelectDisplayName(group);
            parameter.ValueRange = group
                .Select(x => x.ValueRange?.Trim())
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                ?? parameter.ValueRange
                ?? string.Empty;
            parameter.DescriptionKey = descriptionKey;
            parameter.CanGet = MergeAccessFlag(group.Select(x => x.CanGet));
            parameter.CanSet = MergeAccessFlag(group.Select(x => x.CanSet));

            parameter.IsPresentDc96 = IsPresent(group, "dc96");
            parameter.IsPresentDim220 = IsPresent(group, "dim220");
            parameter.IsPresentIkb = IsPresent(group, "ikb");
            parameter.IsPresentPixelgate = IsPresent(group, "pixelgate");
            parameter.IsPresentMobigate = IsPresent(group, "mobigate");
            parameter.IsPresentNetgate = IsPresent(group, "netgate");
            parameter.IsPresentNetgate8 = IsPresent(group, "netgate8");
            parameter.IsPresentPictgate = IsPresent(group, "pictgate");
            parameter.IsPresentPu24 = IsPresent(group, "pu24");
            parameter.IsPresentPu6 = IsPresent(group, "pu6");
        }

        if(db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return added;
    }

    /// <summary>Создаёт ключ SHA-256 для текста описания.</summary>
    public static string CreateDescriptionKey(string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(description)))
            .ToLowerInvariant();
    }

    private static bool IsPresent(IEnumerable<DeviceParameterSeedRow> rows, string deviceType) =>
        rows.Any(x => string.Equals(x.DeviceType, deviceType, StringComparison.OrdinalIgnoreCase));

    private static bool? MergeAccessFlag(IEnumerable<bool?> flags)
    {
        var values = flags.ToList();
        if(values.Any(x => x == false))
            return false;
        if(values.Any(x => x == true))
            return true;
        return null;
    }

    private static string SelectDisplayName(IEnumerable<DeviceParameterSeedRow> rows)
    {
        var candidates = rows
            .Where(x => !string.Equals(x.Name, x.JsonName, StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(x => x.Count())
            .ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Key);
        return candidates.FirstOrDefault() ?? rows.First().Name;
    }

    private static string BuildCommonDescription(IEnumerable<DeviceParameterSeedRow> rows)
    {
        var descriptions = rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Description))
            .GroupBy(x => x.Description!.Trim(), StringComparer.Ordinal)
            .Select(group => new
            {
                Text = group.Key,
                DeviceTypes = group.Select(x => x.DeviceType).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()
            })
            .OrderBy(x => x.DeviceTypes[0], StringComparer.OrdinalIgnoreCase)
            .ToList();

        if(descriptions.Count == 0)
            return string.Empty;
        if(descriptions.Count == 1)
            return descriptions[0].Text;

        return string.Join(
            Environment.NewLine + Environment.NewLine,
            descriptions.Select(x => $"{string.Join(", ", x.DeviceTypes)}: {x.Text}"));
    }

    private static void ValidateCatalog(IEnumerable<DeviceParameterSeedRow> catalog)
    {
        foreach(var item in catalog)
        {
            if(item.Index < 0 || string.IsNullOrWhiteSpace(item.DeviceType) ||
               string.IsNullOrWhiteSpace(item.ObjectType) || string.IsNullOrWhiteSpace(item.DataType) ||
               string.IsNullOrWhiteSpace(item.JsonName) || string.IsNullOrWhiteSpace(item.Name))
            {
                throw new InvalidOperationException(
                    $"Некорректная запись каталога: {item.DeviceType}/{item.ObjectType}/{item.Index}.");
            }

            item.DeviceType = item.DeviceType.Trim().ToLowerInvariant();
            item.ObjectType = item.ObjectType.Trim().ToUpperInvariant();
            item.DataType = item.DataType.Trim();
            item.JsonName = item.JsonName.Trim();
            item.Name = item.Name.Trim();
            item.Description = item.Description?.Trim() ?? string.Empty;
            item.ValueRange = item.ValueRange?.Trim() ?? string.Empty;

            if(!DeviceTypes.Contains(item.DeviceType, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Неизвестный тип устройства '{item.DeviceType}'.");
        }

        var duplicate = catalog.GroupBy(
            x => $"{x.DeviceType}\u001f{MakeParameterKey(x.ObjectType, x.Index)}",
            StringComparer.OrdinalIgnoreCase).FirstOrDefault(x => x.Count() > 1);

        if(duplicate != null)
        {
            var sample = duplicate.First();
            throw new InvalidOperationException(
                $"Параметр {sample.ObjectType}/{sample.Index} повторяется для '{sample.DeviceType}'.");
        }
    }

    private static string MakeParameterKey(string objectType, int index) =>
        $"{objectType.Trim().ToUpperInvariant()}\u001f{index}";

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
        public string? ValueRange { get; set; }
    }
}
